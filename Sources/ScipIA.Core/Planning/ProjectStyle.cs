// Art direction of a generated application: proposed by the model, checked here, chosen by the user.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;

namespace ScipIA.Core.Planning;

public class ProjectStyle
{

    public string Name { get; set; }="";
    public string Description { get; set; }="";
    public string Background { get; set; }="";
    public string Surface { get; set; }="";
    public string Text { get; set; }="";
    public string MutedText { get; set; }="";
    public string Accent { get; set; }="";
    public string AccentText { get; set; }="";
    public int Rounding { get; set; }

}

public class StyleProposal
{

    public List<ProjectStyle> Styles { get; set; }=new List<ProjectStyle>();

}

public static class StyleChecker
{

    // Contrast asked by the accessibility rules for a normal text
    private const double MIN_CONTRAST=4.5;
    private const int MAX_ROUNDING=24;

    public static bool IsColor(string Color)
    {

        return Color.Length==7&&Color[0]=='#'&&int.TryParse(Color.AsSpan(1),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int Ignored);

    }
    // Accepts only the form #RRGGBB, which can be written in a source file without any danger.

    private static double GetBrightness(string Color)
    {

        double Total=0;
        double[] Weights=[0.2126,0.7152,0.0722];

        for(int Index=0;Index<3;Index++)
        {

            double Part=int.Parse(Color.AsSpan(1+Index*2,2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture)/255.0;
            Total+=Weights[Index]*(Part<=0.04045?Part/12.92:Math.Pow((Part+0.055)/1.055,2.4));

        }

        return Total;

    }
    // Returns the relative brightness of a color.

    public static double GetContrast(string First,string Second)
    {

        double FirstLight=GetBrightness(First)+0.05;
        double SecondLight=GetBrightness(Second)+0.05;

        return Math.Max(FirstLight,SecondLight)/Math.Min(FirstLight,SecondLight);

    }
    // Returns the contrast between two colors, from 1 to 21.

    public static bool IsDark(ProjectStyle Style)
    {

        return GetBrightness(Style.Background)<0.18;

    }
    // Tells whether the style is a dark one.

    private static string GetReadable(string Color,params string[] Backs)
    {

        string[] Choices=[Color,"#101418","#FFFFFF","#000000"];
        string Best=Color;
        double BestContrast=0;

        for(int Index=0;Index<Choices.Length;Index++)
        {

            double Worst=double.MaxValue;

            for(int BackIndex=0;BackIndex<Backs.Length;BackIndex++)
                Worst=Math.Min(Worst,GetContrast(Choices[Index],Backs[BackIndex]));

            if(Worst>=MIN_CONTRAST)
                return Choices[Index];

            if(Worst>BestContrast)
            {

                BestContrast=Worst;
                Best=Choices[Index];

            }

        }

        return Best;

    }
    // Keeps a color when it can be read on its backgrounds, otherwise returns a readable one.

    public static ProjectStyle? GetCorrected(ProjectStyle Style)
    {

        string[] Colors=[Style.Background,Style.Surface,Style.Text,Style.MutedText,Style.Accent,Style.AccentText];

        for(int Index=0;Index<Colors.Length;Index++)
        {

            if(!IsColor(Colors[Index]))
                return null;

        }

        // A card as dark as the page is light would leave no readable text color
        string Surface=GetContrast(Style.Background,Style.Surface)>3?Style.Background:Style.Surface;

        return new ProjectStyle
        {

            Name=GetLine(Style.Name,40),
            Description=GetLine(Style.Description,160),
            Background=Style.Background,
            Surface=Surface,
            Text=GetReadable(Style.Text,Style.Background,Surface),
            MutedText=GetReadable(Style.MutedText,Style.Background,Surface),
            Accent=Style.Accent,
            AccentText=GetReadable(Style.AccentText,Style.Accent),
            Rounding=Math.Clamp(Style.Rounding,0,MAX_ROUNDING)

        };

    }
    // Repairs what cannot be read, or returns null when a color is not usable.

    private static string GetLine(string Text,int MaxLength)
    {

        string Line=Text.Replace('\r',' ').Replace('\n',' ').Trim();

        return Line.Length>MaxLength?Line.Substring(0,MaxLength):Line;

    }
    // Keeps a short single line.

    public static List<ProjectStyle> GetDefaults()
    {

        return
        [

            new ProjectStyle { Name="Clair et sobre",Description="Fond clair, cartes blanches et bleu franc.",Background="#F4F6FA",Surface="#FFFFFF",Text="#161B26",MutedText="#525C70",Accent="#2F62D0",AccentText="#FFFFFF",Rounding=8 },
            new ProjectStyle { Name="Sombre et contrasté",Description="Fond presque noir, cartes ardoise et vert d'eau.",Background="#12161C",Surface="#1E252E",Text="#F0F3F6",MutedText="#A9B4C0",Accent="#3FC1A5",AccentText="#0B1613",Rounding=6 },
            new ProjectStyle { Name="Chaleureux",Description="Fond crème, formes rondes et rouge brique.",Background="#FBF4EA",Surface="#FFFFFF",Text="#2B2019",MutedText="#6B5748",Accent="#B4432F",AccentText="#FFFFFF",Rounding=16 }

        ];

    }
    // Returns three safe styles, used when the model does not give enough good ones.

}

public class StyleBuilder
{

    public const int STYLE_COUNT=3;

    private const string SCHEMA="{\"type\":\"object\",\"required\":[\"Styles\"],\"properties\":{\"Styles\":{\"type\":\"array\",\"minItems\":3,\"maxItems\":3,\"items\":{\"type\":\"object\",\"required\":[\"Name\",\"Description\",\"Background\",\"Surface\",\"Text\",\"MutedText\",\"Accent\",\"AccentText\",\"Rounding\"],\"properties\":{\"Name\":{\"type\":\"string\"},\"Description\":{\"type\":\"string\"},\"Background\":{\"type\":\"string\"},\"Surface\":{\"type\":\"string\"},\"Text\":{\"type\":\"string\"},\"MutedText\":{\"type\":\"string\"},\"Accent\":{\"type\":\"string\"},\"AccentText\":{\"type\":\"string\"},\"Rounding\":{\"type\":\"integer\"}}}}}}";

    private readonly IChatEngine Engine;

    public StyleBuilder(IChatEngine Engine)
    {

        this.Engine=Engine;

    }
    // Keeps the engine used to imagine the styles.

    public async Task<List<ProjectStyle>> GetStylesAsync(string Request,string Summary,string Wish,CancellationToken Cancellation)
    {

        // A little freedom here, otherwise the three styles look the same
        ChatRequest Chat=new ChatRequest { Schema=SCHEMA,Temperature=0.8 };
        Chat.Messages.Add(new ChatMessage("system",Prompts.STYLES));
        Chat.Messages.Add(new ChatMessage("user","Application: "+Summary+"\nRequest of the user: "+Request+(Wish==""?"":"\nStyle wanted by the user, which comes first: "+Wish)));
        List<ProjectStyle> Styles=new List<ProjectStyle>();
        ChatResult Answer=await Engine.GetAnswerAsync(Chat,null,Cancellation);

        try
        {

            List<ProjectStyle> Proposed=JsonSerializer.Deserialize<StyleProposal>(Answer.Content)?.Styles??new List<ProjectStyle>();

            for(int Index=0;Index<Proposed.Count&&Styles.Count<STYLE_COUNT;Index++)
            {

                ProjectStyle? Corrected=StyleChecker.GetCorrected(Proposed[Index]);

                if(Corrected is not null)
                    Styles.Add(Corrected);

            }

        }
        catch(JsonException)
        {

            // A style is never worth stopping a project: the default ones are offered below

        }

        List<ProjectStyle> Defaults=StyleChecker.GetDefaults();

        for(int Index=0;Styles.Count<STYLE_COUNT;Index++)
            Styles.Add(Defaults[Index]);

        return Styles;

    }
    // Returns three usable styles, completed with the default ones when needed.

}
