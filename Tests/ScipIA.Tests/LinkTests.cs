// Tests of the link with the phone: real sockets, hostile phones, revocation and end of the delay.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Link;

namespace ScipIA.Tests;

public class ScriptedDesk : ILinkDesk
{

    public LinkState State { get; set; }=new LinkState { StateName="Prêt",MessageCount=1 };
    public List<LinkCommand> Commands { get; }=new List<LinkCommand>();

    public Task<LinkState> GetStateAsync()
    {

        return Task.FromResult(State);

    }
    // Returns the prepared state.

    public Task<List<LinkMessage>> GetMessagesAsync()
    {

        return Task.FromResult(new List<LinkMessage> { new LinkMessage { Kind="answer",Text="Été à Salon" } });

    }
    // Returns one message with accents.

    public Task<LinkReply> GetReplyAsync(LinkCommand Command)
    {

        if(Command.Name=="fail")
            throw new InvalidOperationException("Refus de test");

        Commands.Add(Command);

        return Task.FromResult(new LinkReply { Text="fait" });

    }
    // Records the command.

}

public class RecordingStream : Stream
{

    private readonly Stream Inner;

    public MemoryStream Sent { get; }=new MemoryStream();

    public RecordingStream(Stream Inner)
    {

        this.Inner=Inner;

    }
    // Copies what a phone sends, as a spy on the line would do.

    public override bool CanRead=>true;
    public override bool CanSeek=>false;
    public override bool CanWrite=>true;
    public override long Length=>throw new NotSupportedException();
    public override long Position { get=>throw new NotSupportedException(); set=>throw new NotSupportedException(); }

    public override void Flush()
    {

        Inner.Flush();

    }
    // Passes on.

    public override int Read(byte[] Buffer,int Offset,int Count)
    {

        return Inner.Read(Buffer,Offset,Count);

    }
    // Passes on.

    public override ValueTask<int> ReadAsync(Memory<byte> Buffer,CancellationToken Cancellation=default)
    {

        return Inner.ReadAsync(Buffer,Cancellation);

    }
    // Passes on.

    public override void Write(byte[] Buffer,int Offset,int Count)
    {

        Sent.Write(Buffer,Offset,Count);
        Inner.Write(Buffer,Offset,Count);

    }
    // Records and passes on.

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> Buffer,CancellationToken Cancellation=default)
    {

        Sent.Write(Buffer.Span);

        return Inner.WriteAsync(Buffer,Cancellation);

    }
    // Records and passes on.

    public override long Seek(long Offset,SeekOrigin Origin)
    {

        throw new NotSupportedException();

    }
    // Not used.

    public override void SetLength(long Value)
    {

        throw new NotSupportedException();

    }
    // Not used.

}

public static class LinkTests
{

    private static void SetChecked(bool IsTrue,string Message)
    {

        if(!IsTrue)
            throw new InvalidOperationException(Message);

    }
    // Fails the test when a condition is false.

    private static async Task SetWaitedAsync(Func<bool> Condition,string Name)
    {

        for(int Attempt=0;!Condition();Attempt++)
        {

            if(Attempt>200)
                throw new TimeoutException("Attente trop longue : "+Name);

            await Task.Delay(50);

        }

    }
    // Waits up to ten seconds.

    private static async Task SetRefusedAsync(Func<Task> Attempt,string Message)
    {

        try
        {

            await Attempt();

        }
        catch(Exception)
        {

            return;

        }

        throw new InvalidOperationException(Message);

    }
    // Fails the test when an action is not refused.

    private static string GetFolder()
    {

        return Directory.CreateTempSubdirectory("ScipIA_Link_").FullName;

    }
    // Returns a fresh folder.

    public static async Task SetVisitTestedAsync()
    {

        string DevicesPath=Path.Combine(GetFolder(),"telephones.dat");
        ScriptedDesk Desk=new ScriptedDesk();
        using LinkServer Server=new LinkServer(DevicesPath,Desk);
        Server.SetStarted(IPAddress.Loopback,0);
        SetChecked(Server.GetRemaining()>TimeSpan.FromHours(5.9)&&Server.GetRemaining()<=TimeSpan.FromHours(6),"Duree differente de six heures");

        PairingCode Shown=Server.SetNewPairing("127.0.0.1");
        PairingCode Read=PairingCode.GetCode(Shown.GetQrText())??throw new InvalidOperationException("QR code illisible");
        PairedComputer Computer=await LinkClient.GetPairedAsync(Read,"Pixel de test",CancellationToken.None);
        SetChecked(Computer.DeviceId!=Read.GetDeviceId()&&Computer.Key!=Convert.ToBase64String(Read.GetKey()),"Le code sert de cle definitive");
        await SetRefusedAsync(()=>LinkClient.GetPairedAsync(Read,"Voleur",CancellationToken.None),"Code utilisable deux fois");

        using CancellationTokenSource Life=new CancellationTokenSource();
        LinkClient Phone=new LinkClient(Computer,"Pixel de test");
        Task Running=Phone.SetConnectedAsync(Life.Token);
        await SetWaitedAsync(()=>Phone.State is not null,"premier etat");
        SetChecked(Phone.Messages.Count==0,"Conversation envoyee a une application fermee");
        Phone.SetViewing(true);
        await SetWaitedAsync(()=>Phone.Messages.Count==1&&Phone.Messages[0].Text=="Été à Salon","conversation");

        LinkReply Reply=await Phone.GetReplyAsync(LinkCommand.SEND,("text","Bonjour é"));
        SetChecked(Reply.Text=="fait"&&Desk.Commands[0].GetValue("text")=="Bonjour é","Commande deformee");
        await SetRefusedAsync(()=>Phone.GetReplyAsync("fail"),"Erreur du PC cachee");

        Desk.State=new LinkState { Signal="waiting",StateName="T'attend",Question=new LinkQuestion { Id=7,Title="Lot" },MessageCount=1 };
        await SetWaitedAsync(()=>Phone.State!.Question?.Id==7,"question recue");
        await Phone.GetReplyAsync(LinkCommand.RENEW);
        SetChecked(Server.GetDevices().Count==1&&Server.GetDevices()[0].IsConnected,"Telephone absent de la liste");

        // The phones survive a restart of ScipIA, and the phone comes back alone
        int Port=Server.GetPort();
        Server.SetStopped();
        await SetWaitedAsync(()=>Phone.Status==LinkStatus.Lost,"coupure vue");
        SetChecked(Server.GetRemaining()==TimeSpan.Zero,"Liaison encore ouverte");
        using LinkServer Again=new LinkServer(DevicesPath,Desk);
        Again.SetStarted(IPAddress.Loopback,Port);
        Phone.SetWoken();
        await SetWaitedAsync(()=>Phone.Status==LinkStatus.Connected,"retour apres coupure");

        // A lost phone is cut at once and can never come back
        Again.SetRevoked(Computer.DeviceId);
        await SetWaitedAsync(()=>Phone.Status==LinkStatus.Lost,"revocation immediate");
        Phone.SetWoken();
        await Task.Delay(1500);
        SetChecked(Phone.Status!=LinkStatus.Connected&&Again.GetDevices().Count==0,"Telephone revoque encore accepte");
        SetChecked(new LinkServer(DevicesPath,Desk).GetDevices().Count==0,"Revocation non enregistree");

        Life.Cancel();
        await Running;
        SetChecked(Phone.Status==LinkStatus.Closed,"Le telephone ne s'arrete pas");

    }
    // Plays a whole life: pairing, commands, renewal, cut, return and revocation.

    public static async Task SetHostileTestedAsync()
    {

        ScriptedDesk Desk=new ScriptedDesk();
        using LinkServer Server=new LinkServer(Path.Combine(GetFolder(),"telephones.dat"),Desk);
        Server.SetStarted(IPAddress.Loopback,0);
        PairedComputer Computer=await LinkClient.GetPairedAsync(Server.SetNewPairing("127.0.0.1"),"Pixel",CancellationToken.None);

        // Right identity, wrong key
        using TcpClient Thief=new TcpClient();
        await Thief.ConnectAsync(IPAddress.Loopback,Server.GetPort());
        await SetRefusedAsync(async ()=>
        {

            using SecureChannel Line=await SecureChannel.GetClientChannelAsync(Thief.GetStream(),Computer.DeviceId,RandomNumberGenerator.GetBytes(32),new LinkHello(),CancellationToken.None);
            await Line.GetReceivedAsync(CancellationToken.None);

        },"Mauvaise cle acceptee");

        // Nothing readable on the line
        using TcpClient Client=new TcpClient();
        await Client.ConnectAsync(IPAddress.Loopback,Server.GetPort());
        RecordingStream Spy=new RecordingStream(Client.GetStream());
        SecureChannel Real=await SecureChannel.GetClientChannelAsync(Spy,Computer.DeviceId,Convert.FromBase64String(Computer.Key),new LinkHello { DeviceName="Pixel" },CancellationToken.None);
        LinkCommand Order=new LinkCommand { Id=1,Name=LinkCommand.SEND };
        Order.Values["text"]="MOT_SECRET";
        await Real.SetSentAsync(new LinkFrame { Command=Order },CancellationToken.None);
        await SetWaitedAsync(()=>Desk.Commands.Count==1,"commande recue");
        SetChecked(!Encoding.UTF8.GetString(Spy.Sent.ToArray()).Contains("MOT_SECRET"),"Texte lisible sur le reseau");
        Real.Dispose();

        // The recorded conversation played again must do nothing
        using TcpClient Player=new TcpClient();
        await Player.ConnectAsync(IPAddress.Loopback,Server.GetPort());
        await Player.GetStream().WriteAsync(Spy.Sent.ToArray());
        await Task.Delay(800);
        SetChecked(Desk.Commands.Count==1,"Message rejoue accepte");

        // Noise must neither stop the link nor block it
        for(int Index=0;Index<20;Index++)
        {

            using TcpClient Noise=new TcpClient();
            await Noise.ConnectAsync(IPAddress.Loopback,Server.GetPort());
            await Noise.GetStream().WriteAsync(RandomNumberGenerator.GetBytes(300));

        }

        using CancellationTokenSource Life=new CancellationTokenSource();
        LinkClient Phone=new LinkClient(Computer,"Pixel");
        Task Running=Phone.SetConnectedAsync(Life.Token);
        await SetWaitedAsync(()=>Phone.State is not null,"service apres le bruit");
        Life.Cancel();
        await Running;

    }
    // Tries a wrong key, spying, replaying and noise.

    public static async Task SetRepeatedTestedAsync()
    {

        TcpListener Listener=new TcpListener(IPAddress.Loopback,0);
        Listener.Start();
        using TcpClient Client=new TcpClient();
        Task<TcpClient> Accepting=Listener.AcceptTcpClientAsync();
        await Client.ConnectAsync(IPAddress.Loopback,((IPEndPoint)Listener.LocalEndpoint).Port);
        using TcpClient Other=await Accepting;
        byte[] Key=RandomNumberGenerator.GetBytes(32);
        string Id=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        RecordingStream Spy=new RecordingStream(Client.GetStream());
        Task<(SecureChannel Channel,string DeviceId,LinkHello Hello)> Opening=SecureChannel.GetServerChannelAsync(Other.GetStream(),Asked=>Asked==Id?Key:null,CancellationToken.None);
        using SecureChannel Phone=await SecureChannel.GetClientChannelAsync(Spy,Id,Key,new LinkHello { DeviceName="A" },CancellationToken.None);
        using SecureChannel Computer=(await Opening).Channel;

        await Phone.SetSentAsync(new LinkFrame(),CancellationToken.None);
        await Computer.GetReceivedAsync(CancellationToken.None);

        // The same packet sent twice: the second one has a used number
        byte[] All=Spy.Sent.ToArray();
        long Before=All.Length;
        await Phone.SetSentAsync(new LinkFrame { Hello=new LinkHello { DeviceName="B" } },CancellationToken.None);
        await Computer.GetReceivedAsync(CancellationToken.None);
        byte[] Packet=Spy.Sent.ToArray().AsSpan((int)Before).ToArray();
        await Client.GetStream().WriteAsync(Packet);
        await SetRefusedAsync(()=>Computer.GetReceivedAsync(CancellationToken.None),"Message double accepte");
        Listener.Stop();

    }
    // Sends the same encrypted message twice in the same session.

    public static Task SetCodeTestedAsync()
    {

        string Secret=PairingCode.GetNewSecret();
        PairingCode Code=new PairingCode("100.101.102.103",47615,Secret);
        SetChecked(Secret.Length==32&&Secret!=PairingCode.GetNewSecret(),"Secret trop court ou repete");
        SetChecked(new PairingCode(Code.Address,1,Code.GetGroupedSecret().ToLowerInvariant()).GetDeviceId()==Code.GetDeviceId(),"Saisie a la main refusee");
        SetChecked(PairingCode.GetCode("https://example.com/a/b")is null&&PairingCode.GetCode("SCIPIA1/100.1.1.1/99999/"+Secret) is null&&PairingCode.GetCode("SCIPIA1/pc/1/"+Secret) is null,"QR code etranger accepte");
        SetChecked(PrivateNetwork.IsPrivate(IPAddress.Parse("100.64.0.1"))&&PrivateNetwork.IsPrivate(IPAddress.Parse("100.127.255.254"))&&!PrivateNetwork.IsPrivate(IPAddress.Parse("100.128.0.1"))&&!PrivateNetwork.IsPrivate(IPAddress.Parse("192.168.1.10")),"Adresses Tailscale mal reconnues");

        return Task.CompletedTask;

    }
    // Checks the code typed or scanned, and the addresses accepted.

    public static Task SetSecretFileTestedAsync()
    {

        string FilePath=Path.Combine(GetFolder(),"secret.dat");
        byte[] Text=Encoding.UTF8.GetBytes("Clé");
        SecretProtector.SetSaved(FilePath,Text);
        SetChecked(Encoding.UTF8.GetString(SecretProtector.GetSaved(FilePath)!)=="Clé","Secret relu different");

        if(OperatingSystem.IsWindows())
            SetChecked(!File.ReadAllText(FilePath).Contains("Cl"),"Secret lisible sur le disque");
        else
            SetChecked(File.GetUnixFileMode(FilePath)==(UnixFileMode.UserRead|UnixFileMode.UserWrite),"Secret lisible par les autres");

        return Task.CompletedTask;

    }
    // Writes and reads a protected file.

}
