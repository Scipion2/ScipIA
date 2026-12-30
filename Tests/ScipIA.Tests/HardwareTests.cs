// Tests of the models advised for a computer, played on many of them.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ScipIA.Core.Engine;
using ScipIA.Core.Network;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;

namespace ScipIA.Tests;

public static class HardwareTests
{

    private const long GIGABYTE=1073741824;

    private static void SetChecked(bool IsTrue,string Message)
    {

        if(!IsTrue)
            throw new InvalidOperationException(Message);

    }
    // Fails the test when a condition is false.

    private static Hardware GetComputer(int Memory,double Card,string Graphics)
    {

        // Windows always announces a little less than the figure of the box
        return new Hardware { Memory=(long)(Memory*GIGABYTE*0.99),CardName="Carte",CardMemory=(long)(Card*GIGABYTE*0.98),Graphics=Graphics };

    }
    // Describes a computer.

    private static string GetIds(Hardware Computer,params string[] Installed)
    {

        List<ModelAdvice> Advices=ModelAdvisor.GetAdvices(Computer,Item=>Array.IndexOf(Installed,Item.Id)>=0);
        string Text="";

        for(int Index=0;Index<Advices.Count;Index++)
            Text+=(Index==0?"":" ")+Advices[Index].Offer.Id;

        return Text;

    }
    // Lists the advised models, the first one being the best choice.

    public static Task SetAdviceTestedAsync()
    {

        int[] Memories=[4,8,16,32,64];
        double[] Cards=[0,0.5,4,6,8,12,16,24,32];
        bool IsShown=Environment.GetEnvironmentVariable("SCIPIA_TABLE") is not null;

        for(int MemoryIndex=0;MemoryIndex<Memories.Length;MemoryIndex++)
        {

            int LastQuality=0;

            for(int CardIndex=0;CardIndex<Cards.Length;CardIndex++)
            {

                Hardware Computer=GetComputer(Memories[MemoryIndex],Cards[CardIndex],Cards[CardIndex]==0?"cpu":"cuda");
                List<ModelAdvice> Advices=ModelAdvisor.GetAdvices(Computer,Item=>false);
                string Name=Memories[MemoryIndex]+" Go, carte "+Cards[CardIndex]+" Go";

                if(IsShown)
                    Console.WriteLine(Name.PadRight(24)+string.Join(" | ",Advices.ConvertAll(Item=>Item.Role+" : "+Item.Offer.DisplayName+" ("+Item.Speed.ToString("F0")+")")));

                SetChecked(Advices.Count<=3,"Trop de choix : "+Name);
                SetChecked(Advices.TrueForAll(Item=>ModelAdvisor.IsFitting(Item.Offer,Computer)&&Item.Speed>=ModelAdvisor.LOWEST_SPEED),"Modele inadapte : "+Name);

                // More memory on the card never gives a weaker advice
                int Quality=Advices.Count==0?0:Advices[0].Offer.Quality;
                SetChecked(Quality>=LastQuality,"Conseil moins bon avec une meilleure carte : "+Name);
                LastQuality=Quality;

            }

        }

        SetChecked(GetIds(GetComputer(4,0,"cpu"))=="","Modele propose sur 4 Go");
        SetChecked(GetIds(GetComputer(8,0,"cpu"))=="qwen3.5-4b","PC modeste : "+GetIds(GetComputer(8,0,"cpu")));
        SetChecked(GetIds(GetComputer(32,24,"cuda")).StartsWith("puissant",StringComparison.Ordinal)||GetIds(GetComputer(32,24,"cuda")).StartsWith("qwen3.8-27b-q6",StringComparison.Ordinal),"Grosse carte mal servie");

        // The models already installed are kept, no other size of them is proposed
        SetChecked(GetIds(GetComputer(32,4,"cuda"),"leger","rapide","puissant")=="rapide puissant","PC de depart : "+GetIds(GetComputer(32,4,"cuda"),"leger","rapide","puissant"));

        // A model far too heavy, copied from another computer, does not hide the good one
        SetChecked(GetIds(GetComputer(8,0,"cpu"),"puissant")=="qwen3.5-4b","Modele trop lourd garde");

        for(int Index=0;Index<ModelAdvisor.OFFERS.Length;Index++)
        {

            ModelOffer Offer=ModelAdvisor.OFFERS[Index];
            SetChecked(Downloader.IsOfficial(new Uri(Offer.Source.Address))&&Offer.Source.Hash.Length==64&&Offer.Source.Address.EndsWith("/"+Offer.Source.FileName,StringComparison.Ordinal)&&!Offer.Source.Address.Contains("/main/"),"Source douteuse : "+Offer.Id);
            SetChecked(Index==0||Offer.Quality>ModelAdvisor.OFFERS[Index-1].Quality,"Ordre faux : "+Offer.Id);

        }

        return Task.CompletedTask;

    }
    // Checks the advice on 45 computers and the list itself.

    public static Task SetCatalogTestedAsync()
    {

        AppPaths Paths=new AppPaths(Directory.CreateTempSubdirectory("ScipIA_Catalog_").FullName);
        ModelCatalog Catalog=new ModelCatalog(Paths);
        SetChecked(Catalog.Profiles.Count==0,"Modeles absents affiches");

        // Two sizes of the same model must not be mixed up
        File.WriteAllText(Path.Combine(Paths.Models,"Qwen3.8-27B-UD-IQ3_S.gguf"),"");
        Catalog=new ModelCatalog(Paths);
        SetChecked(Catalog.Profiles.Count==1&&Catalog.Profiles[0].Id=="qwen3.8-27b-q3"&&Catalog.IsInstalled(ModelAdvisor.GetOffer("qwen3.8-27b-q3")!)&&!Catalog.IsInstalled(ModelAdvisor.GetOffer("puissant")!),"Fichier copie mal reconnu");

        // Settings of the version 0.7: kept, with the new scale
        AppPaths Old=new AppPaths(Directory.CreateTempSubdirectory("ScipIA_Catalog_").FullName);
        File.WriteAllText(Path.Combine(Old.Models,"catalogue.json"),"[{\"Id\":\"rapide\",\"DisplayName\":\"Qwen3.6 35B-A3B\",\"FilePattern\":\"Qwen3.6-35B-A3B\",\"Power\":2,\"LoadMode\":\"none\"},{\"Id\":\"perso\",\"DisplayName\":\"Perso\",\"FilePattern\":\"perso\",\"Power\":2}]");
        File.WriteAllText(Path.Combine(Old.Models,"Qwen3.6-35B-A3B-UD-IQ4_XS.gguf"),"");
        Catalog=new ModelCatalog(Old);
        SetChecked(Catalog.Profiles.Count==2&&Catalog.GetProfile("rapide")!.LoadMode=="none"&&Catalog.GetProfile("rapide")!.Power==62&&Catalog.GetProfile("perso")!.Power==2,"Reglages perdus");

        return Task.CompletedTask;

    }
    // Checks the list of installed models, new and old.

    public static Task SetReadingTestedAsync()
    {

        Hardware Computer=HardwareReader.GetHardware();
        Console.WriteLine("         "+Computer.GetCardText()+" ; "+Computer.GetMemoryText());
        SetChecked(Computer.Memory>GIGABYTE&&Computer.CardMemory>=0,"Materiel mal lu");
        SetChecked(!new Hardware { CardName="Intel UHD",CardMemory=134217728,Graphics="vulkan" }.HasCard,"Circuit integre pris pour une carte");

        return Task.CompletedTask;

    }
    // Reads the computer that runs the tests.

}
