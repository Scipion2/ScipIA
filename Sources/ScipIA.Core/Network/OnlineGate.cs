// Single door to the internet: closed by default, opened by the user for a limited time.
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Core.Network;

public class OnlineGate : IDisposable
{

    public static readonly TimeSpan MAX_DURATION=TimeSpan.FromHours(1);

    private readonly object Lock=new object();
    private CancellationTokenSource? Session;
    private DateTimeOffset End=DateTimeOffset.MinValue;

    public void SetOnline(TimeSpan Duration)
    {

        if(Duration<=TimeSpan.Zero||Duration>MAX_DURATION)
            throw new ArgumentOutOfRangeException(nameof(Duration),"La durée doit etre comprise entre 0 et 60 minutes.");

        lock(Lock)
        {

            SetOffline();
            End=DateTimeOffset.UtcNow+Duration;
            Session=new CancellationTokenSource(Duration);

        }

    }
    // Opens the door for the given time. Must only follow an explicit answer of the user.

    public void SetOffline()
    {

        lock(Lock)
        {

            // Cancelling also interrupts the downloads in progress
            Session?.Cancel();
            Session?.Dispose();
            Session=null;
            End=DateTimeOffset.MinValue;

        }

    }
    // Closes the door immediately.

    public TimeSpan GetRemaining()
    {

        lock(Lock)
        {

            TimeSpan Remaining=End-DateTimeOffset.UtcNow;

            return Session is null||Session.IsCancellationRequested||Remaining<TimeSpan.Zero?TimeSpan.Zero:Remaining;

        }

    }
    // Returns the time left before the automatic cut.

    public CancellationToken GetSessionToken()
    {

        lock(Lock)
        {

            if(Session is null||Session.IsCancellationRequested)
                throw new InvalidOperationException("ScipIA est hors ligne. Autorise d'abord le mode en ligne.");

            return Session.Token;

        }

    }
    // Returns a token cancelled when the online time ends, or refuses when offline.

    public void Dispose()
    {

        SetOffline();

    }
    // Closes the door with the application.

}

public class OnlineHandler : DelegatingHandler
{

    private readonly OnlineGate Gate;

    public OnlineHandler(OnlineGate Gate,HttpMessageHandler InnerHandler) : base(InnerHandler)
    {

        this.Gate=Gate;

    }
    // Places the gate in front of a network handler.

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage Request,CancellationToken Cancellation)
    {

        using CancellationTokenSource Linked=CancellationTokenSource.CreateLinkedTokenSource(Cancellation,Gate.GetSessionToken());

        HttpResponseMessage Response=await base.SendAsync(Request,Linked.Token);

        // The body is read here, so the cut also applies to it
        await Response.Content.LoadIntoBufferAsync(Linked.Token);

        return Response;

    }
    // Lets a request through only while the door is open.

}
