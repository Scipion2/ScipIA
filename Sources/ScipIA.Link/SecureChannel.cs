// Encrypted and authenticated exchange between one phone and the computer, above any stream.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Link;

public class SecureChannel : IDisposable
{

    public const int KEY_SIZE=32;

    private const int ID_SIZE=16;
    private const int SALT_SIZE=32;
    private const int TAG_SIZE=16;
    private const int NONCE_SIZE=12;
    private const int MAX_PUBLIC_KEY_SIZE=512;
    private const int MAX_FRAME_SIZE=8*1024*1024;
    private const int MAX_FIRST_FRAME_SIZE=4096;

    private static readonly byte[] MAGIC=Encoding.ASCII.GetBytes("SCIPIA1\n");

    private readonly Stream Line;
    private readonly AesGcm SendCipher;
    private readonly AesGcm ReceiveCipher;
    private readonly SemaphoreSlim SendLock=new SemaphoreSlim(1,1);
    private ulong SendCount;
    private ulong ReceiveCount;

    private SecureChannel(Stream Line,byte[] SendKey,byte[] ReceiveKey)
    {

        this.Line=Line;
        SendCipher=new AesGcm(SendKey,TAG_SIZE);
        ReceiveCipher=new AesGcm(ReceiveKey,TAG_SIZE);

    }
    // Keeps one key per direction.

    //[Section Opening]

    public static async Task<SecureChannel> GetClientChannelAsync(Stream Line,string DeviceId,byte[] Key,LinkHello Hello,CancellationToken Cancellation)
    {

        using ECDiffieHellman Own=ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] Opening=GetOpening(MAGIC,GetIdBytes(DeviceId),RandomNumberGenerator.GetBytes(SALT_SIZE),Own.PublicKey.ExportSubjectPublicKeyInfo());
        await Line.WriteAsync(Opening,Cancellation);
        await Line.FlushAsync(Cancellation);

        byte[] Answer=await GetOpeningReadAsync(Line,SALT_SIZE,Cancellation);
        (byte[] ToComputer,byte[] ToPhone)=GetSessionKeys(Own,Answer,SALT_SIZE,Key,Opening);
        SecureChannel Channel=new SecureChannel(Line,ToComputer,ToPhone);

        // Proves that the phone knows the key, before the computer says anything
        await Channel.SetSentAsync(new LinkFrame { Hello=Hello },Cancellation);

        return Channel;

    }
    // Opens the exchange from the phone.

    public static async Task<(SecureChannel Channel,string DeviceId,LinkHello Hello)> GetServerChannelAsync(Stream Line,Func<string,byte[]?> GetKey,CancellationToken Cancellation)
    {

        byte[] Opening=await GetOpeningReadAsync(Line,MAGIC.Length+ID_SIZE+SALT_SIZE,Cancellation);

        if(!Opening.AsSpan(0,MAGIC.Length).SequenceEqual(MAGIC))
            throw new CryptographicException("Correspondant inconnu.");

        string DeviceId=Convert.ToHexString(Opening,MAGIC.Length,ID_SIZE);

        // An unknown phone goes through the same steps with a random key, so it learns nothing
        byte[] Key=GetKey(DeviceId)??RandomNumberGenerator.GetBytes(KEY_SIZE);
        using ECDiffieHellman Own=ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] Answer=GetOpening(RandomNumberGenerator.GetBytes(SALT_SIZE),Own.PublicKey.ExportSubjectPublicKeyInfo());
        await Line.WriteAsync(Answer,Cancellation);
        await Line.FlushAsync(Cancellation);

        (byte[] ToComputer,byte[] ToPhone)=GetSessionKeys(Own,Opening,MAGIC.Length+ID_SIZE+SALT_SIZE,Key,Opening,Answer);
        SecureChannel Channel=new SecureChannel(Line,ToPhone,ToComputer);

        try
        {

            LinkFrame First=await Channel.GetReceivedAsync(MAX_FIRST_FRAME_SIZE,Cancellation);

            return (Channel,DeviceId,First.Hello??throw new CryptographicException("Présentation absente."));

        }
        catch
        {

            Channel.Dispose();
            throw;

        }

    }
    // Opens the exchange from the computer. Fails unless the phone proves its key.

    private static byte[] GetOpening(params byte[][] Parts)
    {

        using MemoryStream Text=new MemoryStream();
        byte[] Length=new byte[2];

        for(int Index=0;Index<Parts.Length;Index++)
        {

            // Only the public key, placed last, has a variable size
            if(Index==Parts.Length-1)
            {

                BinaryPrimitives.WriteUInt16BigEndian(Length,(ushort)Parts[Index].Length);
                Text.Write(Length);

            }

            Text.Write(Parts[Index]);

        }

        return Text.ToArray();

    }
    // Joins the parts of the first message.

    private static async Task<byte[]> GetOpeningReadAsync(Stream Line,int FixedSize,CancellationToken Cancellation)
    {

        byte[] Start=new byte[FixedSize+2];
        await Line.ReadExactlyAsync(Start,Cancellation);
        int Size=BinaryPrimitives.ReadUInt16BigEndian(Start.AsSpan(FixedSize));

        if(Size==0||Size>MAX_PUBLIC_KEY_SIZE)
            throw new CryptographicException("Ouverture invalide.");

        byte[] Whole=new byte[Start.Length+Size];
        Start.CopyTo(Whole,0);
        await Line.ReadExactlyAsync(Whole.AsMemory(Start.Length),Cancellation);

        return Whole;

    }
    // Reads the first message, with a strict limit of size.

    private static (byte[] ToComputer,byte[] ToPhone) GetSessionKeys(ECDiffieHellman Own,byte[] Other,int OtherFixedSize,byte[] Key,byte[] Opening,byte[]? Answer=null)
    {

        using ECDiffieHellman Peer=ECDiffieHellman.Create();
        Peer.ImportSubjectPublicKeyInfo(Other.AsSpan(OtherFixedSize+2),out int Read);

        if(Peer.KeySize!=256||Read!=Other.Length-OtherFixedSize-2)
            throw new CryptographicException("Clé invalide.");

        // The shared key proves who speaks, the exchange makes each session unique and past ones unreadable
        byte[] Shared=Own.DeriveKeyFromHash(Peer.PublicKey,HashAlgorithmName.SHA256);
        byte[] Secret=new byte[Shared.Length+Key.Length];
        Shared.CopyTo(Secret,0);
        Key.CopyTo(Secret,Shared.Length);
        byte[] Whole=new byte[Opening.Length+(Answer??Other).Length];
        Opening.CopyTo(Whole,0);
        (Answer??Other).CopyTo(Whole,Opening.Length);
        byte[] Salt=SHA256.HashData(Whole);

        return (HKDF.DeriveKey(HashAlgorithmName.SHA256,Secret,KEY_SIZE,Salt,Encoding.ASCII.GetBytes("ScipIA phone to computer")),
            HKDF.DeriveKey(HashAlgorithmName.SHA256,Secret,KEY_SIZE,Salt,Encoding.ASCII.GetBytes("ScipIA computer to phone")));

    }
    // Mixes the shared key, a temporary exchange and both first messages.

    private static byte[] GetIdBytes(string DeviceId)
    {

        byte[] Id=Convert.FromHexString(DeviceId);

        return Id.Length==ID_SIZE?Id:throw new CryptographicException("Identité invalide.");

    }
    // Reads the identity of a phone.

    //[Section Exchange]

    private static byte[] GetNonce(ulong Count)
    {

        byte[] Nonce=new byte[NONCE_SIZE];
        BinaryPrimitives.WriteUInt64BigEndian(Nonce.AsSpan(NONCE_SIZE-8),Count);

        return Nonce;

    }
    // Numbers the messages: a repeated, missing or moved one can no longer be read.

    public async Task SetSentAsync(LinkFrame Frame,CancellationToken Cancellation)
    {

        byte[] Text=JsonSerializer.SerializeToUtf8Bytes(Frame,LinkJson.Default.LinkFrame);

        if(Text.Length+TAG_SIZE>MAX_FRAME_SIZE)
            throw new InvalidDataException("Message trop long.");

        await SendLock.WaitAsync(Cancellation);

        try
        {

            byte[] Packet=new byte[4+Text.Length+TAG_SIZE];
            BinaryPrimitives.WriteInt32BigEndian(Packet,Text.Length+TAG_SIZE);
            SendCipher.Encrypt(GetNonce(SendCount),Text,Packet.AsSpan(4,Text.Length),Packet.AsSpan(4+Text.Length,TAG_SIZE),Packet.AsSpan(0,4));
            SendCount++;
            await Line.WriteAsync(Packet,Cancellation);
            await Line.FlushAsync(Cancellation);

        }
        finally
        {

            SendLock.Release();

        }

    }
    // Encrypts and sends one message.

    public Task<LinkFrame> GetReceivedAsync(CancellationToken Cancellation)
    {

        return GetReceivedAsync(MAX_FRAME_SIZE,Cancellation);

    }
    // Receives one message.

    private async Task<LinkFrame> GetReceivedAsync(int MaxSize,CancellationToken Cancellation)
    {

        byte[] Length=new byte[4];
        await Line.ReadExactlyAsync(Length,Cancellation);
        int Size=BinaryPrimitives.ReadInt32BigEndian(Length);

        if(Size<TAG_SIZE||Size>MaxSize)
            throw new CryptographicException("Message invalide.");

        byte[] Packet=new byte[Size];
        await Line.ReadExactlyAsync(Packet,Cancellation);
        byte[] Text=new byte[Size-TAG_SIZE];
        ReceiveCipher.Decrypt(GetNonce(ReceiveCount),Packet.AsSpan(0,Text.Length),Packet.AsSpan(Text.Length),Text,Length);
        ReceiveCount++;

        return JsonSerializer.Deserialize(Text,LinkJson.Default.LinkFrame)??throw new InvalidDataException("Message vide.");

    }
    // Checks and decrypts one message, any change makes it fail.

    public void Dispose()
    {

        SendCipher.Dispose();
        ReceiveCipher.Dispose();
        Line.Dispose();

    }
    // Forgets the keys and closes the line.

}
