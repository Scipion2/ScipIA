// Versions of ScipIA, and the phone application given by this computer.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using ScipIA.Core.Network;

namespace ScipIA.Api;

public partial class ScipiaSession
{

    // Replaced by the tests, which publish their own versions
    public Updater Updates { get; set; }

    // Size of each piece sent to the phone, in bytes
    private const int PHONE_PART_SIZE=393216;

    public static Version CurrentVersion=>typeof(ScipiaSession).Assembly.GetName().Version!;

    // The number of the application follows the one of ScipIA: 0.9.1 gives 901
    public int PhoneVersion=>File.Exists(PhonePath)?CurrentVersion.Major*10000+CurrentVersion.Minor*100+CurrentVersion.Build:0;
    private string PhonePath=>Path.Combine(Paths.Root,"Telephone","ScipIA.apk");
    private string PhoneHash="";

    public async Task<(byte[] Content,long Size,string Hash)> GetPhonePartAsync(long Position)
    {

        await using FileStream Source=new FileStream(PhonePath,FileMode.Open,FileAccess.Read,FileShare.Read);

        if(PhoneHash=="")
            PhoneHash=Convert.ToHexString(await SHA256.HashDataAsync(Source));

        if(Position<0||Position>=Source.Length)
            throw new InvalidOperationException("Position hors du fichier.");

        Source.Position=Position;
        byte[] Content=new byte[Math.Min(PHONE_PART_SIZE,Source.Length-Position)];
        await Source.ReadExactlyAsync(Content);

        return (Content,Source.Length,PhoneHash);

    }
    // Reads a part of the phone application, never another file.

}
