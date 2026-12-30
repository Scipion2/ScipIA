// Link to the computer, shared by the interface and the background service.

using System;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public static class PhoneLink
{

    private static readonly object Lock=new object();
    private static CancellationTokenSource? Life;

    public static LinkClient? Client { get; private set; }

    // Raised from any thread
    public static event Action? Changed;

    public static LinkClient? SetStarted(IPhoneSystem Phone)
    {

        lock(Lock)
        {

            if(Client is not null)
                return Client;

            PairedComputer? Computer=Phone.GetComputer();

            if(Computer is null)
                return null;

            LinkClient NewClient=new LinkClient(Computer,Phone.DeviceName);
            NewClient.Changed+=()=>Changed?.Invoke();
            Life=new CancellationTokenSource();
            CancellationToken Token=Life.Token;
            Client=NewClient;
            _=Task.Run(()=>NewClient.SetConnectedAsync(Token));

            return NewClient;

        }

    }
    // Returns the running link, or starts it with the paired computer.

    public static void SetStopped()
    {

        lock(Lock)
        {

            Life?.Cancel();
            Life=null;
            Client=null;

        }

        Changed?.Invoke();

    }
    // Closes the link.

}
