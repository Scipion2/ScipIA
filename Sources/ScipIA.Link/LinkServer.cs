// Computer side of the link: waits for the paired phones, for a limited time only.

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Link;

public partial class LinkServer : IDisposable
{

    public static readonly TimeSpan DURATION=TimeSpan.FromHours(6);
    public static readonly TimeSpan PAIRING_DURATION=TimeSpan.FromMinutes(5);
    private const int MAX_OPENINGS=8;

    private readonly object Lock=new object();
    private readonly string DevicesPath;
    private readonly ILinkDesk Desk;
    private readonly List<PairedDevice> Devices;
    private readonly List<Connection> Connections=new List<Connection>();
    private CancellationTokenSource? Session;
    private TcpListener? Listener;
    private DateTime End;
    private PairingCode? Pairing;

    // Last problem met while saving a phone, empty when all is well
    public string Problem { get; private set; }="";

    // Raised from any thread
    public event Action? Changed;
    public event Action<string>? DevicePaired;

    private class Connection
    {

        public string DeviceId { get; init; }="";
        public SecureChannel Channel { get; init; }=null!;
        public CancellationTokenSource Life { get; init; }=null!;
        public SemaphoreSlim Wake { get; }=new SemaphoreSlim(0);

        // True while the application is open on the screen of the phone
        public volatile bool IsViewing;

    }

    public LinkServer(string DevicesPath,ILinkDesk Desk)
    {

        this.DevicesPath=DevicesPath;
        this.Desk=Desk;
        Devices=GetSavedDevices(DevicesPath);

    }
    // Loads the paired phones. Nothing listens yet.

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

    private void SetWoken()
    {

        lock(Lock)
        {

            for(int Index=0;Index<Connections.Count;Index++)
                Connections[Index].Wake.Release();

        }

    }
    // Sends the state again to every phone.

    //[Section End]

    public void Dispose()
    {

        SetStopped();

    }
    // Closes the link with the application.

}
