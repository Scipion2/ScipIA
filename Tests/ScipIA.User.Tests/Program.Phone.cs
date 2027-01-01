// Tests of the link, played with a real client.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using ScipIA.Api;
using ScipIA.Core.Storage;
using ScipIA.Link;
using ScipIA.User.Desktop.Views;

namespace ScipIA.User.Tests;

public static partial class Program
{

    private static async Task SetPhoneTestedAsync(MainWindow Window,ScipiaSession Session,AppPaths Paths,ScriptedEngine Engine)
    {

        PhoneView Page=GetNamed<PhoneView>(Window,"Phone");
        Page.GetAddress=()=>null;
        Page.IsNetworkInstalled=()=>false;
        SetClicked(GetNamed<Button>(Window,"PhoneButton"));
        await SetPictureAsync(Window,"8-telephone");
        SetClicked(GetNamed<Button>(Window,"StartButton"));
        SetChecked(GetNamed<TextBlock>(Window,"ProblemText").Text!.Contains("Tailscale"),"Absence de Tailscale non expliquee");
        SetChecked(GetNamed<Button>(Window,"TailscaleButton").IsEffectivelyVisible&&GetNamed<Button>(Window,"TailscaleButton").Content as string=="Installer Tailscale","Tailscale non propose");
        await SetPictureAsync(Window,"8-telephone-sans-tailscale");

        Page.IsNetworkInstalled=()=>true;
        Page.GetAddress=()=>IPAddress.Loopback;
        Page.Port=0;
        SetClicked(GetNamed<Button>(Window,"AddButton"));
        await SetPictureAsync(Window,"9-telephone-code");
        SetChecked(GetNamed<Border>(Window,"CodePanel").IsVisible,"QR code absent");
        await SetPictureAsync(Window,"9-telephone-code");

        // The picture itself is read, as the camera of the phone would do
        PairingCode Code=PairingCode.GetCode(GetQrText(Path.Combine(PictureFolder,"9-telephone-code.png")))??throw new InvalidOperationException("QR code illisible a l'ecran");
        PairedComputer Computer=await Task.Run(()=>LinkClient.GetPairedAsync(Code,"Pixel de test",CancellationToken.None));
        using CancellationTokenSource Life=new CancellationTokenSource();
        LinkClient Phone=new LinkClient(Computer,"Pixel de test");
        Task Running=Task.Run(()=>Phone.SetConnectedAsync(Life.Token));
        Phone.SetViewing(true);
        await SetWaitedAsync(()=>Phone.State is not null&&Phone.Messages.Count>0,"etat sur le telephone");
        SetChecked(Phone.State!.Projects.Count==1&&Phone.State.Projects[0].DoneCount==2&&Phone.State.Projects[0].Files.Count==2,"Projet mal decrit");
        await SetPictureAsync(Window,"10-telephone-connecte");

        await Phone.GetReplyAsync(LinkCommand.SEND,("text","Et en C ?"),("mode","talk"));
        await SetWaitedAsync(()=>Phone.Messages[^1].Kind=="answer","reponse sur le telephone");

        // The phone did not name a project: the one just built is followed, and the exchange is remembered
        SetChecked(Session.GetMemory("Demo").Exchanges.Count==1&&Phone.State!.Topic=="Demo","Projet non suivi par la discussion");
        SetChecked(GetButton(Window,"Retoucher Demo avec cet échange") is not null,"Passage a la retouche absent");

        // A whole project, driven and approved from the phone only
        await SetFailedAsync(()=>Phone.GetReplyAsync(LinkCommand.SEND,("text","x"),("mode","build"),("title","2048")),"Nom impossible accepte");
        await Phone.GetReplyAsync(LinkCommand.SEND,("text","Un programme qui dit bonjour"),("mode","build"),("title","Projet téléphone"),("language","C#"));
        await SetWaitedAsync(()=>Phone.State!.Question is not null,"premier lot sur le telephone");
        LinkQuestion First=Phone.State!.Question!;
        SetChecked(First.Detail.Contains("Greeting/Greeter.cs")&&First.AcceptText=="Autoriser ce lot"&&Phone.State.Signal=="waiting","Lot mal decrit : "+First.Detail);
        SetChecked(!Directory.Exists(Path.Combine(Paths.Projects,"ProjetTelephone")),"Fichier ecrit avant l'accord du telephone");
        await SetFailedAsync(()=>Phone.GetReplyAsync(LinkCommand.CLEAR),"Conversation effacee pendant un travail");
        await Phone.GetReplyAsync(LinkCommand.ANSWER,("id",First.Id.ToString()),("accepted","1"));
        await SetFailedAsync(()=>Phone.GetReplyAsync(LinkCommand.ANSWER,("id",First.Id.ToString()),("accepted","1")),"Deux reponses a la meme question");
        await SetWaitedAsync(()=>Phone.State!.Question is not null&&Phone.State.Question.Id!=First.Id,"second lot sur le telephone");
        await Phone.GetReplyAsync(LinkCommand.ANSWER,("id",Phone.State.Question!.Id.ToString()),("accepted","1"));
        await SetWaitedAsync(()=>Phone.State!.Signal=="completed"&&!Phone.State.IsBusy,"fin sur le telephone");
        SetChecked(File.Exists(Path.Combine(Paths.Projects,"ProjetTelephone","bin","Debug","net10.0","ProjetTelephone.dll")),"Projet du telephone non compile");
        LinkReply Text=await Phone.GetReplyAsync(LinkCommand.FILE,("project","ProjetTelephone"),("path","Program.cs"));
        SetChecked(Text.Text.Contains("Greeter.GetText"),"Code illisible du telephone");
        await SetFailedAsync(()=>Phone.GetReplyAsync(LinkCommand.FILE,("project","ProjetTelephone"),("path","../../Journaux/parametres.json")),"Fichier hors projet lisible");

        // Everything else a click can do
        await Phone.GetReplyAsync(LinkCommand.OFFLINE);
        SetChecked(Session.Gate.GetRemaining()==TimeSpan.Zero,"Internet non coupe");
        await Phone.GetReplyAsync(LinkCommand.ONLINE,("minutes","15"));
        SetChecked(Session.Gate.GetRemaining()>TimeSpan.FromMinutes(14),"Internet non ouvert");
        await Phone.GetReplyAsync(LinkCommand.SETTINGS,("blocks","1"),("files","4"),("corrections","12"));
        SetChecked(Session.Settings.MaxFilesPerBlock==4&&Session.Settings.MaxCorrections==12,"Reglages non appliques");
        SetChecked((await Phone.GetReplyAsync(LinkCommand.PARTS)).Parts!.Count>5,"Installation non decrite");
        await Phone.GetReplyAsync(LinkCommand.MODEL,("id","leger"));
        SetChecked(Engine.Model!.Id=="leger","Modele non change");
        await Phone.GetReplyAsync(LinkCommand.SEND,("text","Question longue"),("mode","talk"));
        await SetWaitedAsync(()=>Phone.State!.IsBusy,"travail vu du telephone");
        await Phone.GetReplyAsync(LinkCommand.STOP);
        await SetWaitedAsync(()=>!Phone.State!.IsBusy,"arret du telephone");
        await Phone.GetReplyAsync(LinkCommand.RENEW);

        // A lost phone: two clicks
        await SetAnsweredAsync(Window,"Révoquer");
        await SetPictureAsync(Window,"11-telephone-revocation");
        await SetAnsweredAsync(Window,"Oui, révoquer");
        await SetWaitedAsync(()=>Phone.Status==LinkStatus.Lost,"telephone revoque");
        Life.Cancel();
        await Running;
        SetClicked(GetNamed<Button>(Window,"StopButton",Page));
        SetChecked(GetNamed<TextBlock>(Window,"LinkTitle").Text=="Liaison coupée","Liaison encore active");

    }
    // Drives the computer with a real phone client: pairing, project, settings, revocation.

    private static string GetQrText(string PicturePath)
    {

        using SkiaSharp.SKBitmap Picture=SkiaSharp.SKBitmap.Decode(PicturePath);
        byte[] Pixels=new byte[Picture.Width*Picture.Height];

        for(int Index=0;Index<Pixels.Length;Index++)
            Pixels[Index]=Picture.GetPixel(Index%Picture.Width,Index/Picture.Width).Green;

        ZXing.BinaryBitmap Source=new ZXing.BinaryBitmap(new ZXing.Common.HybridBinarizer(new ZXing.PlanarYUVLuminanceSource(Pixels,Picture.Width,Picture.Height,0,0,Picture.Width,Picture.Height,false)));

        return new ZXing.QrCode.QRCodeReader().decode(Source,new Dictionary<ZXing.DecodeHintType,object> { [ZXing.DecodeHintType.TRY_HARDER]=true })?.Text??"";

    }
    // Reads the QR code of a picture.

    private static async Task SetFailedAsync(Func<Task> Attempt,string Message)
    {

        try
        {

            await Attempt();

        }
        catch(InvalidOperationException)
        {

            return;

        }

        throw new TimeoutException(Message);

    }
    // Fails when the computer does not refuse.

}
