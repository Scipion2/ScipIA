// Downloads the official Tailscale application and refuses any other file.

using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.User.Mobile;

public record PackageDownload(string Address,long Size,string Hash)
{

    private const int BUFFER_SIZE=131072;

    // Hash published by Tailscale next to the file
    public static readonly PackageDownload TAILSCALE=new PackageDownload("https://pkgs.tailscale.com/stable/tailscale-android-universal-1.106.7.apk",
        107919953,"de7e58c3c3fbda418580a9048a5d4e12edebf57990ac2c2aa44ddc78f3109463");

    public async Task SetSavedAsync(HttpClient Client,string TargetPath,Action<int> Progress,CancellationToken Cancellation)
    {

        using HttpResponseMessage Response=await Client.GetAsync(Address,HttpCompletionOption.ResponseHeadersRead,Cancellation);
        Response.EnsureSuccessStatusCode();
        using IncrementalHash Hasher=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] Buffer=new byte[BUFFER_SIZE];
        long Received=0;
        int LastPercent=-1;

        await using(Stream Source=await Response.Content.ReadAsStreamAsync(Cancellation))
        await using(FileStream Target=File.Create(TargetPath))
        {

            for(int Count=await Source.ReadAsync(Buffer,Cancellation);Count>0;Count=await Source.ReadAsync(Buffer,Cancellation))
            {

                Received+=Count;

                // A longer answer is not the expected file: no need to fill the phone
                if(Received>Size)
                    break;

                Hasher.AppendData(Buffer,0,Count);
                await Target.WriteAsync(Buffer.AsMemory(0,Count),Cancellation);
                int Percent=(int)(Received*100/Size);

                if(Percent==LastPercent)
                    continue;

                LastPercent=Percent;
                Progress(Percent);

            }

        }

        if(Received==Size&&string.Equals(Convert.ToHexString(Hasher.GetHashAndReset()),Hash,StringComparison.OrdinalIgnoreCase))
            return;

        File.Delete(TargetPath);
        throw new IOException(Received<Size?"Le téléchargement a été coupé. Réessaie.":"Fichier refusé : ce n'est pas celui publié par Tailscale.");

    }
    // Saves the file, kept only when its size and its hash are right.

}
