// Finds the address given to this computer by Tailscale, the only one the link listens on.

using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ScipIA.Link;

public static class PrivateNetwork
{

    public static IPAddress? GetAddress()
    {

        NetworkInterface[] Cards=NetworkInterface.GetAllNetworkInterfaces();

        for(int CardIndex=0;CardIndex<Cards.Length;CardIndex++)
        {

            // The name is checked too: some mobile routers use the same range of addresses
            if(Cards[CardIndex].OperationalStatus==OperationalStatus.Down||!(Cards[CardIndex].Name+Cards[CardIndex].Description).Contains("tailscale",StringComparison.OrdinalIgnoreCase))
                continue;

            UnicastIPAddressInformationCollection Addresses=Cards[CardIndex].GetIPProperties().UnicastAddresses;

            for(int Index=0;Index<Addresses.Count;Index++)
            {

                if(IsPrivate(Addresses[Index].Address))
                    return Addresses[Index].Address;

            }

        }

        return null;

    }
    // Returns the Tailscale address, or null when Tailscale is absent or disconnected.

    public static bool IsPrivate(IPAddress Address)
    {

        if(Address.IsIPv4MappedToIPv6)
            Address=Address.MapToIPv4();

        byte[] Bytes=Address.GetAddressBytes();

        return Address.AddressFamily==AddressFamily.InterNetwork&&Bytes[0]==100&&Bytes[1]>=64&&Bytes[1]<128;

    }
    // Checks the range 100.64.0.0/10 reserved by Tailscale for its devices.

}
