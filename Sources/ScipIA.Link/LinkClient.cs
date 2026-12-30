// Phone side of the link: stays connected, comes back alone after a cut.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Link;

public enum LinkStatus
{

    Closed,
    Connecting,
    Connected,
    Lost

}

public class LinkClient
{

    // More than two missing signs of life mean a dead line
    private static readonly TimeSpan SILENCE_LIMIT=TimeSpan.FromSeconds(150);
    private static readonly TimeSpan OPENING_LIMIT=TimeSpan.FromSeconds(20);
    private static readonly TimeSpan REPLY_LIMIT=TimeSpan.FromSeconds(60);
    private static readonly int[] WAIT_SECONDS=[2,5,10,30,60];

    private readonly PairedComputer Computer;
    private readonly string DeviceName;
    private readonly ConcurrentDictionary<long,TaskCompletionSource<LinkReply>> Waiting=new ConcurrentDictionary<long,TaskCompletionSource<LinkReply>>();
    private readonly SemaphoreSlim Wake=new SemaphoreSlim(0);
    private SecureChannel? Channel;
    private long CommandCount;
    private volatile bool IsViewing;

    public LinkStatus Status { get; private set; }
    public LinkState? State { get; private set; }

    // Moment of the last state, to keep counting between two of them
    public DateTime StateTime { get; private set; }
    public List<LinkMessage> Messages { get; private set; }=new List<LinkMessage>();

    // Raised from any thread
    public event Action? Changed;

    public LinkClient(PairedComputer Computer,string DeviceName)
    {

        this.Computer=Computer;
        this.DeviceName=DeviceName;

    }
    // Prepares the link with a paired computer.

    //[Section Pairing]

    public static async Task<PairedComputer> GetPairedAsync(PairingCode Code,string DeviceName,CancellationToken Cancellation)
    {

        using CancellationTokenSource Limit=CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Limit.CancelAfter(OPENING_LIMIT);
        using TcpClient Client=new TcpClient();

        try
        {

            await Client.ConnectAsync(Code.Address,Code.Port,Limit.Token);

        }
        catch(Exception Error) when(Error is SocketException or OperationCanceledException)
        {

            throw new IOException("Le PC ne répond pas. Vérifie que Tailscale est connecté sur les deux appareils et que Windows autorise ScipIA dans son pare-feu.");

        }

        try
        {

            using SecureChannel Line=await SecureChannel.GetClientChannelAsync(Client.GetStream(),Code.GetDeviceId(),Code.GetKey(),new LinkHello { DeviceName=DeviceName },Limit.Token);
            LinkWelcome Welcome=(await Line.GetReceivedAsync(Limit.Token)).Welcome??throw new InvalidDataException();

            return new PairedComputer { Address=Code.Address,Port=Code.Port,Name=Welcome.ComputerName,DeviceId=Welcome.DeviceId,Key=Welcome.Key };

        }
        catch(Exception)
        {

            throw new IOException("Code refusé. Il ne sert qu'une fois, pendant 5 minutes : affiche-en un nouveau sur le PC.");

        }

    }
    // Exchanges the code of the screen for a lasting key.

    //[Section Connection]

    public async Task SetConnectedAsync(CancellationToken Cancellation)
    {

        int Failures=0;

        for(;!Cancellation.IsCancellationRequested;)
        {

            // Kept as lost during the new attempts, so the screen does not blink
            if(Status!=LinkStatus.Lost)
                SetStatus(LinkStatus.Connecting);

            bool WasConnected=false;

            try
            {

                await SetServedAsync(()=>WasConnected=true,Cancellation);

            }
            catch(Exception)
            {

                // Whatever the reason, the answer is to try again

            }

            Channel=null;
            SetWaitingFailed();

            if(Cancellation.IsCancellationRequested)
                break;

            Failures=WasConnected?0:Failures+1;
            SetStatus(LinkStatus.Lost);

            try
            {

                await Wake.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS[Math.Min(Failures,WAIT_SECONDS.Length-1)]),Cancellation);

            }
            catch(OperationCanceledException)
            {

                break;

            }

        }

        SetStatus(LinkStatus.Closed);

    }
    // Keeps the link alive until it is cancelled.

    private async Task SetServedAsync(Action Connected,CancellationToken Cancellation)
    {

        using TcpClient Client=new TcpClient { NoDelay=true };
        using CancellationTokenSource Limit=CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Limit.CancelAfter(OPENING_LIMIT);
        await Client.ConnectAsync(Computer.Address,Computer.Port,Limit.Token);
        using SecureChannel Line=await SecureChannel.GetClientChannelAsync(Client.GetStream(),Computer.DeviceId,
            Convert.FromBase64String(Computer.Key),new LinkHello { DeviceName=DeviceName },Limit.Token);

        for(bool IsFirst=true;;IsFirst=false)
        {

            LinkFrame Frame=await Line.GetReceivedAsync(Limit.Token);
            Limit.CancelAfter(SILENCE_LIMIT);

            if(IsFirst)
            {

                Connected();
                Channel=Line;
                SetStatus(LinkStatus.Connected);
                _=SetViewSentAsync();

            }

            if(Frame.Reply is not null&&Waiting.TryRemove(Frame.Reply.Id,out TaskCompletionSource<LinkReply>? Answer))
                Answer.TrySetResult(Frame.Reply);

            if(Frame.Messages is not null)
                Messages=Frame.Messages;

            if(Frame.State is not null)
            {

                State=Frame.State;
                StateTime=DateTime.UtcNow;

            }

            Changed?.Invoke();

        }

    }
    // Connects once and reads everything until the line breaks.

    private void SetStatus(LinkStatus Value)
    {

        if(Status==Value)
            return;

        Status=Value;
        Changed?.Invoke();

    }
    // Announces a change of the connection.

    public void SetWoken()
    {

        if(Status==LinkStatus.Lost&&Wake.CurrentCount==0)
            Wake.Release();

    }
    // Tries again now instead of waiting.

    //[Section Commands]

    public async Task<LinkReply> GetReplyAsync(string Name,params (string Key,string Value)[] Values)
    {

        SecureChannel Line=Channel??throw new IOException("Le PC est injoignable pour le moment.");
        LinkCommand Command=new LinkCommand { Id=Interlocked.Increment(ref CommandCount),Name=Name };

        for(int Index=0;Index<Values.Length;Index++)
            Command.Values[Values[Index].Key]=Values[Index].Value;

        TaskCompletionSource<LinkReply> Answer=new TaskCompletionSource<LinkReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        Waiting[Command.Id]=Answer;

        try
        {

            using CancellationTokenSource Limit=new CancellationTokenSource(REPLY_LIMIT);
            await Line.SetSentAsync(new LinkFrame { Command=Command },Limit.Token);
            LinkReply Reply=await Answer.Task.WaitAsync(Limit.Token);

            return Reply.Error==""?Reply:throw new InvalidOperationException(Reply.Error);

        }
        catch(Exception Error) when(Error is OperationCanceledException or IOException or ObjectDisposedException)
        {

            throw new IOException("Réponse non reçue. Vérifie l'état affiché avant de recommencer.");

        }
        finally
        {

            Waiting.TryRemove(Command.Id,out TaskCompletionSource<LinkReply>? Ignored);

        }

    }
    // Sends a command and waits for the answer of the computer.

    public void SetViewing(bool IsOpen)
    {

        IsViewing=IsOpen;

        if(IsOpen)
            SetWoken();

        _=SetViewSentAsync();

    }
    // Tells whether the application is on the screen.

    private async Task SetViewSentAsync()
    {

        try
        {

            if(Channel is not null)
                await GetReplyAsync(LinkCommand.VIEW,("open",IsViewing?"1":"0"));

        }
        catch(Exception)
        {

            // Sent again at the next connection

        }

    }
    // Sends the view to the computer.

    private void SetWaitingFailed()
    {

        KeyValuePair<long,TaskCompletionSource<LinkReply>>[] Items=Waiting.ToArray();

        for(int Index=0;Index<Items.Length;Index++)
            Items[Index].Value.TrySetException(new IOException());

    }
    // Releases the commands left without an answer.

}
