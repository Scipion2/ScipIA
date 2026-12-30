// Lists the models known by ScipIA and finds their files on disk.
using System;
using System.Collections.Generic;
using System.IO;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Engine;

public class ModelProfile
{

    public string Id { get; set; }="";
    public string DisplayName { get; set; }="";
    public string Usage { get; set; }="";

    // Any .gguf file whose name contains this text is accepted
    public string FilePattern { get; set; }="";

    // Higher means better at code, and slower
    public int Power { get; set; }
    public int ContextSize { get; set; }=16384;

    // Longest thinking before an answer, in tokens. -1 removes the limit
    public int ReasoningBudget { get; set; }=1536;

    // Way of loading the file: auto, or none when a measure proved it faster
    public string LoadMode { get; set; }="auto";

    // Extra llama-server arguments, editable in catalogue.json
    public List<string> Arguments { get; set; }=new List<string>();

}

public class ModelCatalog
{

    private readonly AppPaths Paths;
    // Time during which the list of the files is not read again: the phone asks for it every second
    private static readonly TimeSpan FILES_DURATION=TimeSpan.FromSeconds(5);

    private readonly string CatalogPath;
    private readonly object FilesLock=new object();
    private string[] Files=[];
    private DateTime FilesEnd=DateTime.MinValue;

    public List<ModelProfile> Profiles { get; }

    public ModelCatalog(AppPaths Paths)
    {

        this.Paths=Paths;
        CatalogPath=Path.Combine(Paths.Models,"catalogue.json");
        List<ModelProfile>? Saved=JsonStore.GetValue<List<ModelProfile>>(CatalogPath);

        Profiles=Saved??new List<ModelProfile>();
        SetFilesMatched();

        if(Saved is null)
            SetSaved();

    }
    // Loads the editable catalogue, or creates it from the files already there.

    private void SetFilesMatched()
    {

        bool IsChanged=false;

        for(int Index=0;Index<ModelAdvisor.OFFERS.Length;Index++)
        {

            ModelOffer Offer=ModelAdvisor.OFFERS[Index];
            ModelProfile? Known=GetProfile(Offer.Id);

            // Until the version 0.7, the power went from 1 to 3
            if(Known is not null&&Known.Power<=3)
            {

                Known.Power=Offer.Quality;
                IsChanged=true;

            }

            // Files copied from another computer
            if(Known is null&&File.Exists(Path.Combine(Paths.Models,Offer.Source.FileName)))
            {

                Profiles.Add(GetNewProfile(Offer));
                IsChanged=true;

            }

        }

        if(IsChanged)
            SetSaved();

    }
    // Adds the known models found on the disk.

    public void SetOfferAdded(ModelOffer Offer)
    {

        SetFilesForgotten();

        if(GetProfile(Offer.Id) is not null)
            return;

        Profiles.Add(GetNewProfile(Offer));
        SetSaved();

    }
    // Adds a model that has just been installed.

    public bool IsInstalled(ModelOffer Offer)
    {

        ModelProfile? Known=GetProfile(Offer.Id);

        return Known is null?File.Exists(Path.Combine(Paths.Models,Offer.Source.FileName)):GetModelFile(Known) is not null;

    }
    // Tells whether the file of a known model is there.

    public void SetSaved()
    {

        JsonStore.SetValue(CatalogPath,Profiles);

    }
    // Writes the catalogue on disk.

    private static ModelProfile GetNewProfile(ModelOffer Offer)
    {

        return new ModelProfile { Id=Offer.Id,DisplayName=Offer.DisplayName,Usage=Offer.Usage,FilePattern=Path.GetFileNameWithoutExtension(Offer.Source.FileName),Power=Offer.Quality };

    }
    // Prepares the settings of a known model.

    public ModelProfile? GetProfile(string Id)
    {

        for(int Index=0;Index<Profiles.Count;Index++)
        {

            if(string.Equals(Profiles[Index].Id,Id,StringComparison.OrdinalIgnoreCase))
                return Profiles[Index];

        }

        return null;

    }
    // Finds a profile by its identifier.

    private string[] GetFiles()
    {

        lock(FilesLock)
        {

            if(DateTime.UtcNow<FilesEnd)
                return Files;

            Files=Directory.GetFiles(Paths.Models,"*.gguf",SearchOption.AllDirectories);
            Array.Sort(Files,StringComparer.OrdinalIgnoreCase);
            FilesEnd=DateTime.UtcNow+FILES_DURATION;

            return Files;

        }

    }
    // Lists the model files, read from the disk every five seconds at most.

    public void SetFilesForgotten()
    {

        lock(FilesLock)
            FilesEnd=DateTime.MinValue;

    }
    // Reads the disk again at the next request.

    public string? GetModelFile(ModelProfile Profile)
    {

        string[] Known=GetFiles();

        for(int Index=0;Index<Known.Length;Index++)
        {

            string Name=Path.GetFileName(Known[Index]);

            // mmproj and mtp files are companions of a model, not models
            bool IsCompanion=Name.StartsWith("mmproj",StringComparison.OrdinalIgnoreCase)||Name.StartsWith("mtp",StringComparison.OrdinalIgnoreCase);

            if(!IsCompanion&&Name.Contains(Profile.FilePattern,StringComparison.OrdinalIgnoreCase))
                return Known[Index];

        }

        return null;

    }
    // Returns the file of a model, or null when it has not been downloaded.

    public ModelProfile? GetStrongestInstalled()
    {

        ModelProfile? Strongest=null;

        for(int Index=0;Index<Profiles.Count;Index++)
        {

            if(GetModelFile(Profiles[Index]) is not null&&(Strongest is null||Profiles[Index].Power>Strongest.Power))
                Strongest=Profiles[Index];

        }

        return Strongest;

    }
    // Returns the most capable model present on disk.

}
