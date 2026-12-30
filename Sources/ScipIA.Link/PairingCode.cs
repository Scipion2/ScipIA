// Single use code shown as a QR code by the computer and read by the phone.

using System;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ScipIA.Link;

public class PairingCode
{

    public const int DEFAULT_PORT=47615;

    // No I, L, O or U: they are too easy to misread when typed by hand
    private const string LETTERS="0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int SECRET_SIZE=20;
    private const string PREFIX="SCIPIA1";

    public string Address { get; }
    public int Port { get; }
    public string Secret { get; }

    public PairingCode(string Address,int Port,string Secret)
    {

        this.Address=Address;
        this.Port=Port;
        this.Secret=GetCleaned(Secret);

    }
    // Keeps the address of the computer and the secret.

    public static string GetNewSecret()
    {

        byte[] Bytes=RandomNumberGenerator.GetBytes(SECRET_SIZE);
        StringBuilder Text=new StringBuilder();
        int Buffer=0;
        int BitCount=0;

        for(int Index=0;Index<Bytes.Length;Index++)
        {

            Buffer=(Buffer<<8|Bytes[Index])&0xFFFF;
            BitCount+=8;

            for(;BitCount>=5;BitCount-=5)
                Text.Append(LETTERS[Buffer>>(BitCount-5)&31]);

        }

        return Text.ToString();

    }
    // Draws a secret of 160 bits, written with 32 letters.

    private static string GetCleaned(string Secret)
    {

        return Secret.ToUpperInvariant().Replace(" ","").Replace("-","").Replace('O','0').Replace('I','1').Replace('L','1');

    }
    // Forgives the usual typing mistakes.

    public string GetGroupedSecret()
    {

        StringBuilder Text=new StringBuilder();

        for(int Index=0;Index<Secret.Length;Index++)
            Text.Append(Index>0&&Index%4==0?" ":"").Append(Secret[Index]);

        return Text.ToString();

    }
    // Writes the secret in groups of four, easier to type.

    public string GetQrText()
    {

        return PREFIX+"/"+Address+"/"+Port+"/"+Secret;

    }
    // Returns the text placed in the QR code.

    public static PairingCode? GetCode(string QrText)
    {

        string[] Parts=QrText.Trim().Split('/');

        return Parts.Length==4&&Parts[0]==PREFIX&&int.TryParse(Parts[2],out int Port)&&Port is >0 and <65536&&IsUsable(Parts[1],Parts[3])?new PairingCode(Parts[1],Port,Parts[3]):null;

    }
    // Reads a QR code, or returns null when it is not a ScipIA one.

    public static bool IsUsable(string Address,string Secret)
    {

        string Cleaned=GetCleaned(Secret);

        if(Cleaned.Length!=SECRET_SIZE*8/5||!IPAddress.TryParse(Address,out IPAddress? Parsed)||Parsed is null)
            return false;

        for(int Index=0;Index<Cleaned.Length;Index++)
        {

            if(LETTERS.IndexOf(Cleaned[Index])<0)
                return false;

        }

        return true;

    }
    // Checks an address and a secret before using them.

    public string GetDeviceId()
    {

        return Convert.ToHexString(GetDerived("ScipIA pairing identity",16));

    }
    // Returns the temporary identity used during the pairing.

    public byte[] GetKey()
    {

        return GetDerived("ScipIA pairing key",SecureChannel.KEY_SIZE);

    }
    // Returns the temporary key used during the pairing.

    private byte[] GetDerived(string Purpose,int Size)
    {

        return HKDF.DeriveKey(HashAlgorithmName.SHA256,Encoding.ASCII.GetBytes(Secret),Size,null,Encoding.ASCII.GetBytes(Purpose));

    }
    // Derives a value from the secret.

}
