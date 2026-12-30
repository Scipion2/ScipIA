// Connections in progress: proof of identity, states sent and commands received.

using System;
using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Link;

public partial class LinkServer
{

    private static readonly TimeSpan OPENING_LIMIT=TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SEND_LIMIT=TimeSpan.FromSeconds(30);
    private static readonly TimeSpan VIEW_PERIOD=TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SIGN_PERIOD=TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim Openings=new SemaphoreSlim(MAX_OPENINGS,MAX_OPENINGS);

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
            Device=new PairedDevice
            {

                Id=Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
                Key=Convert.ToBase64String(RandomNumberGenerator.GetBytes(SecureChannel.KEY_SIZE)),
                Name=Name==""?"Téléphone":Name.Length>60?Name.Substring(0,60):Name,
                Added=DateTime.UtcNow,
                LastSeen=DateTime.UtcNow

            };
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

}
