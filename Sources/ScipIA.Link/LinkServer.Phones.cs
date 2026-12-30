// Phones allowed to join this computer: pairing, list and revocation.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;

namespace ScipIA.Link;

public partial class LinkServer
{

    private DateTime PairingEnd;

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

}
