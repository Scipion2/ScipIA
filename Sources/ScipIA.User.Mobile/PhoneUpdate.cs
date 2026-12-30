// Receives the new version of the application from the computer, through the encrypted link.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public static class PhoneUpdate
{

    private const long MAX_SIZE=200000000;

    public static async Task SetSavedAsync(Func<long,Task<LinkReply>> GetPart,string TargetPath,Action<int> Progress)
    {

        using IncrementalHash Hasher=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string Hash="";
        long Size=1;

        await using(FileStream Target=File.Create(TargetPath))
        {

            for(long Position=0;Position<Size;Position=Target.Position)
            {

                LinkReply Part=await GetPart(Position);
                byte[] Content=Convert.FromBase64String(Part.Text);

                // The computer may itself have been updated in the middle
                if(Part.FileSize>MAX_SIZE||Content.Length==0||Position>0&&(Part.FileSize!=Size||Part.FileHash!=Hash))
                    throw new IOException("Le PC a envoyé un fichier incomplet. Réessaie.");

                Size=Part.FileSize;
                Hash=Part.FileHash;
                Hasher.AppendData(Content);
                await Target.WriteAsync(Content);
                Progress((int)(Target.Position*100/Size));

            }

        }

        if(string.Equals(Convert.ToHexString(Hasher.GetHashAndReset()),Hash,StringComparison.OrdinalIgnoreCase))
            return;

        File.Delete(TargetPath);
        throw new IOException("Le fichier reçu est abîmé. Réessaie.");

    }
    // Asks for the file part by part, then checks the whole.

}
