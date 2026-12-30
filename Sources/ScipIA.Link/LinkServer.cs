// Computer side of the link: waits for the paired phones, for a limited time only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Link;

public class LinkServer : IDisposable
{

    public static readonly TimeSpan DURATION=TimeSpan.FromHours(6);
    public static readonly TimeSpan PAIRING_DURATION=TimeSpan.FromMinutes(5);

    private static readonly TimeSpan OPENING_LIMIT=TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SEND_LIMIT=TimeSpan.FromSeconds(30);
    private static readonly TimeSpan VIEW_PERIOD=TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SIGN_PERIOD=TimeSpan.FromSeconds(60);
    private const int MAX_OPENINGS=8;

    private class Connection
    {

        public string DeviceId { get; init; }="";
        public SecureChannel Channel { get; init; }=null!;
        public CancellationTokenSource Life { get; init; }=null!;
        public SemaphoreSlim Wake { get; }=new SemaphoreSlim(0);

        // True while the application is open on the screen of the phone
        public volatile bool IsViewing;

    }

    private readonly object Lock=new object();
    private readonly string DevicesPath;
    private readonly ILinkDesk Desk;
    private readonly List<PairedDevice> Devices;
    private readonly List<Connection> Connections=new List<Connection>();
    private readonly SemaphoreSlim Openings=new SemaphoreSlim(MAX_OPENINGS,MAX_OPENINGS);
    private CancellationTokenSource? Session;
    private TcpListener? Listener;
    private DateTime End;
    private PairingCode? Pairing;
    private DateTime PairingEnd;

    // Last problem met while saving a phone, empty when all is well
    public string Problem { get; private set; }="";

    // Raised from any thread
    public event Action? Changed;
    public event Action<string>? DevicePaired;

    public LinkServer(string DevicesPath,ILinkDesk Desk)
    {

        this.DevicesPath=DevicesPath;
        this.Desk=Desk;
        Devices=GetSavedDevices(DevicesPath);

    }
    // Loads the paired phones. Nothing listens yet.

    private static List<PairedDevice> GetSavedDevices(string DevicesPath)
    {

        try
        {

            byte[]? Text=SecretProtector.GetSaved(DevicesPath);

            return Text is null?new List<PairedDevice>():JsonSerializer.Deserialize(Text,LinkJson.Default.ListPairedDevice)??new List<PairedDevice>();

        }
        catch(Exception Error) when(Error is CryptographicException or JsonException)
        {

            // Unreadable keys are useless: the phones simply have to be paired again
            return new List<PairedDevice>();

        }

    }
    // Reads the phones saved on disk.

    private void SetDevicesSaved()
    {

        SecretProtector.SetSaved(DevicesPath,JsonSerializer.SerializeToUtf8Bytes(Devices,LinkJson.Default.ListPairedDevice));

    }
    // Saves the phones, always called inside the lock.

    //[Section Duration]

    public void SetStarted(IPAddress Address,int Port)
    {

        lock(Lock)
        {

            SetStopped();
            TcpListener NewListener=new TcpListener(Address,Port);
            NewListener.Start(MAX_OPENINGS);
            Listener=NewListener;
            Session=new CancellationTokenSource(DURATION);
            End=DateTime.UtcNow+DURATION;
            CancellationToken Token=Session.Token;
            Token.Register(()=>
            {

                NewListener.Stop();
                Changed?.Invoke();

            });
            _=Task.Run(()=>SetPhonesAcceptedAsync(NewListener,Token));

        }

        Changed?.Invoke();

    }
    // Opens the link for six hours. Must only follow a click of the user.

    public void SetMoved(IPAddress Address)
    {

        lock(Lock)
        {

            if(Session is null||Session.IsCancellationRequested||Listener is null)
                return;

            int Port=((IPEndPoint)Listener.LocalEndpoint).Port;
            Listener.Stop();
            TcpListener NewListener=new TcpListener(Address,Port);
            NewListener.Start(MAX_OPENINGS);
            Listener=NewListener;
            CancellationToken Token=Session.Token;
            Token.Register(NewListener.Stop);
            _=Task.Run(()=>SetPhonesAcceptedAsync(NewListener,Token));

        }

    }
    // Listens again after a cut of Tailscale, without changing the time left.

    public void SetStopped()
    {

        lock(Lock)
        {

            CancellationTokenSource? Old=Session;
            Session=null;
            Pairing=null;
            Listener=null;

            // Cancelling closes the listener and every connection
            Old?.Cancel();
            Old?.Dispose();

        }

        Changed?.Invoke();

    }
    // Closes the link at once.

    public void SetRenewed()
    {

        lock(Lock)
        {

            if(Session is null||Session.IsCancellationRequested)
                throw new InvalidOperationException("La liaison est coupée. Active-la depuis le PC.");

            Session.CancelAfter(DURATION);
            End=DateTime.UtcNow+DURATION;

        }

        SetWoken();
        Changed?.Invoke();

    }
    // Restarts the six hours, counted from now.

    public TimeSpan GetRemaining()
    {

        lock(Lock)
        {

            TimeSpan Remaining=End-DateTime.UtcNow;

            return Session is null||Session.IsCancellationRequested||Remaining<TimeSpan.Zero?TimeSpan.Zero:Remaining;

        }

    }
    // Returns the time left before the automatic cut.

    public int GetPort()
    {

        lock(Lock)
            return Listener is null?0:((IPEndPoint)Listener.LocalEndpoint).Port;

    }
    // Returns the port really used.

    //[Section Phones]

    public PairingCode SetNewPairing(string Address)
    {

        lock(Lock)
        {

            if(Session is null)
                throw new InvalidOperationException("La liaison est coupée.");

            Pairing=new PairingCode(Address,GetPort(),PairingCode.GetNewSecret());
            PairingEnd=DateTime.UtcNow+PAIRING_DURATION;

            return Pairing;

        }

    }
    // Draws a code usable once, during five minutes.

    public void SetPairingClosed()
    {

        lock(Lock)
            Pairing=null;

    }
    // Forgets the code shown on the screen.

    public TimeSpan GetPairingRemaining()
    {

        lock(Lock)
        {

            TimeSpan Remaining=PairingEnd-DateTime.UtcNow;

            return Pairing is null||Remaining<TimeSpan.Zero?TimeSpan.Zero:Remaining;

        }

    }
    // Returns the time left to use the code.

    public List<(PairedDevice Device,bool IsConnected)> GetDevices()
    {

        lock(Lock)
        {

            List<(PairedDevice Device,bool IsConnected)> Result=new List<(PairedDevice Device,bool IsConnected)>();

            for(int Index=0;Index<Devices.Count;Index++)
            {

                string Id=Devices[Index].Id;
                Result.Add((Devices[Index],Connections.Exists(Item=>Item.DeviceId==Id)));

            }

            return Result;

        }

    }
    // Lists the paired phones and tells which ones are connected.

    public void SetRevoked(string DeviceId)
    {

        lock(Lock)
        {

            Devices.RemoveAll(Item=>Item.Id==DeviceId);
            SetConnectionsClosed(DeviceId);
            SetDevicesSaved();

        }

        Changed?.Invoke();

    }
    // Forgets a phone and cuts it immediately: its key opens nothing anymore.

    private void SetConnectionsClosed(string DeviceId)
    {

        for(int Index=Connections.Count-1;Index>=0;Index--)
        {

            if(Connections[Index].DeviceId!=DeviceId)
                continue;

            // Removed first: the cancelled connection also removes itself
            Connection Closed=Connections[Index];
            Connections.RemoveAt(Index);
            Closed.Life.Cancel();

        }

    }
    // Cuts the connections of a phone, always called inside the lock.

    private byte[]? GetKey(string DeviceId)
    {

        lock(Lock)
        {

            if(Pairing is not null&&PairingEnd>DateTime.UtcNow&&Pairing.GetDeviceId()==DeviceId)
                return Pairing.GetKey();

            PairedDevice? Device=Devices.Find(Item=>Item.Id==DeviceId);

            return Device is null?null:Convert.FromBase64String(Device.Key);

        }

    }
    // Returns the key of a phone or of the current pairing.

    //[Section Connections]

    private async Task SetPhonesAcceptedAsync(TcpListener Source,CancellationToken Cancellation)
    {

        for(;!Cancellation.IsCancellationRequested&&Listener==Source;)
        {

            try
            {

                await Openings.WaitAsync(Cancellation);
                TcpClient Client;

                try
                {

                    Client=await Source.AcceptTcpClientAsync(Cancellation);

                }
                catch
                {

                    Openings.Release();
                    throw;

                }

                _=Task.Run(()=>SetPhoneServedAsync(Client,Cancellation));

            }
            catch(Exception Error) when(Error is OperationCanceledException or ObjectDisposedException)
            {

                return;

            }
            catch(SocketException)
            {

                // One failed connection must not close the link
                await Task.Delay(500,CancellationToken.None);

            }

        }

    }
    // Accepts the connections until the end of the link.

    private async Task SetPhoneServedAsync(TcpClient Client,CancellationToken Cancellation)
    {

        using TcpClient Owned=Client;
        Client.NoDelay=true;
        SecureChannel? Channel=null;
        string DeviceId;
        LinkHello Hello;

        try
        {

            using CancellationTokenSource Limit=CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
            Limit.CancelAfter(OPENING_LIMIT);
            (Channel,DeviceId,Hello)=await SecureChannel.GetServerChannelAsync(Client.GetStream(),GetKey,Limit.Token);

            if(await SetPairingDoneAsync(Channel,DeviceId,Hello,Limit.Token))
            {

                Channel.Dispose();
                return;

            }

        }
        catch(Exception)
        {

            // Wrong key, unknown program or cut: nothing is answered
            Channel?.Dispose();
            return;

        }
        finally
        {

            Openings.Release();

        }

        using CancellationTokenSource Life=CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Connection Current=new Connection { DeviceId=DeviceId,Channel=Channel,Life=Life };

        try
        {

            if(!SetConnectionAdded(Current,Hello))
                return;

            Changed?.Invoke();
            await Channel.SetSentAsync(new LinkFrame { Welcome=new LinkWelcome { ComputerName=Environment.MachineName } },Life.Token);
            Task Sending=SetStateSentAsync(Current);
            Task Receiving=SetCommandsReceivedAsync(Current);
            await Task.WhenAny(Sending,Receiving);
            Life.Cancel();
            await Task.WhenAll(Sending,Receiving);

        }
        catch(Exception)
        {

            // The phone left or was cut: it comes back by itself when it can

        }
        finally
        {

            lock(Lock)
                Connections.Remove(Current);

            Channel.Dispose();
            Changed?.Invoke();

        }

    }
    // Serves one phone, from its proof of identity to its departure.

    private bool SetConnectionAdded(Connection Current,LinkHello Hello)
    {

        lock(Lock)
        {

            PairedDevice? Device=Devices.Find(Item=>Item.Id==Current.DeviceId);

            // Revoked while the connection was opening
            if(Device is null)
                return false;

            // A phone that changed of network leaves a dead connection behind it
            SetConnectionsClosed(Current.DeviceId);
            Connections.Add(Current);
            Device.LastSeen=DateTime.UtcNow;
            SetDevicesSaved();

            return true;

        }

    }
    // Registers the connection of a known phone.

    private async Task<bool> SetPairingDoneAsync(SecureChannel Channel,string DeviceId,LinkHello Hello,CancellationToken Cancellation)
    {

        PairedDevice Device;

        lock(Lock)
        {

            if(Devices.Exists(Item=>Item.Id==DeviceId))
                return false;

            // Used once: the code is dead before the answer leaves
            if(Pairing is null||Pairing.GetDeviceId()!=DeviceId)
                throw new CryptographicException("Code déjà utilisé.");

            Pairing=null;
            string Name=Hello.DeviceName.Trim();
            Device=new PairedDevice { Id=Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),Key=Convert.ToBase64String(RandomNumberGenerator.GetBytes(SecureChannel.KEY_SIZE)),Name=Name==""?"Téléphone":Name.Length>60?Name.Substring(0,60):Name,Added=DateTime.UtcNow,LastSeen=DateTime.UtcNow };
            Devices.Add(Device);

            try
            {

                SetDevicesSaved();
                Problem="";

            }
            catch(Exception Error)
            {

                Devices.Remove(Device);
                Problem="Téléphone non enregistré : "+Error.Message;
                Changed?.Invoke();
                throw;

            }

        }

        await Channel.SetSentAsync(new LinkFrame { Welcome=new LinkWelcome { DeviceId=Device.Id,Key=Device.Key,ComputerName=Environment.MachineName } },Cancellation);
        DevicePaired?.Invoke(Device.Name);
        Changed?.Invoke();

        return true;

    }
    // Gives a lasting key to the phone that knows the code, returns false for a phone already known.

    private async Task SetStateSentAsync(Connection Current)
    {

        CancellationToken Cancellation=Current.Life.Token;
        string LastSignature="";
        long LastMessages=-1;
        Stopwatch Since=Stopwatch.StartNew();

        for(;;)
        {

            LinkState State=await Desk.GetStateAsync();
            State.LinkSeconds=GetRemaining().TotalSeconds;
            string Signature=State.GetSignature();
            bool IsDue=Since.Elapsed>=(Current.IsViewing&&State.IsBusy?VIEW_PERIOD:SIGN_PERIOD);
            using CancellationTokenSource Limit=CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
            Limit.CancelAfter(SEND_LIMIT);

            if(Signature!=LastSignature||IsDue)
            {

                await Current.Channel.SetSentAsync(new LinkFrame { State=State },Limit.Token);
                LastSignature=Signature;
                Since.Restart();

            }

            // The conversation is only sent to an open application, to spare the battery
            if(Current.IsViewing&&State.MessageCount!=LastMessages)
            {

                await Current.Channel.SetSentAsync(new LinkFrame { Messages=await Desk.GetMessagesAsync() },Limit.Token);
                LastMessages=State.MessageCount;

            }

            if(await Current.Wake.WaitAsync(TimeSpan.FromSeconds(1),Cancellation))
                LastSignature="";

        }

    }
    // Sends what changed, and a regular sign of life.

    private void SetWoken()
    {

        lock(Lock)
        {

            for(int Index=0;Index<Connections.Count;Index++)
                Connections[Index].Wake.Release();

        }

    }
    // Sends the state again to every phone.

    private async Task SetCommandsReceivedAsync(Connection Current)
    {

        for(;;)
        {

            LinkFrame Frame=await Current.Channel.GetReceivedAsync(Current.Life.Token);

            // Answered beside, so a slow command never delays an approval
            if(Frame.Command is not null)
                _=SetCommandAnsweredAsync(Current,Frame.Command);

        }

    }
    // Reads the commands of a phone.

    private async Task SetCommandAnsweredAsync(Connection Current,LinkCommand Command)
    {

        LinkReply Reply;

        try
        {

            if(Command.Name==LinkCommand.VIEW)
            {

                Current.IsViewing=Command.GetValue("open")=="1";
                Reply=new LinkReply();

            }
            else if(Command.Name==LinkCommand.RENEW)
            {

                SetRenewed();
                Reply=new LinkReply { Text="Liaison prolongée de 6 heures." };

            }
            else
                Reply=await Desk.GetReplyAsync(Command);

        }
        catch(Exception Error)
        {

            Reply=new LinkReply { Error=Error.Message };

        }

        Reply.Id=Command.Id;

        try
        {

            await Current.Channel.SetSentAsync(new LinkFrame { Reply=Reply },Current.Life.Token);
            Current.Wake.Release();

        }
        catch(Exception)
        {

            // The phone left meanwhile, it will see the result in the next state

        }

    }
    // Runs one command and answers it.

    public void Dispose()
    {

        SetStopped();

    }
    // Closes the link with the application.

}
