// Asks the model for three styles.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;

namespace ScipIA.Core.Planning;

public class StyleProposal
{

    public List<ProjectStyle> Styles { get; set; }=new List<ProjectStyle>();

}

public class StyleBuilder
{

    public const int STYLE_COUNT=3;

    private const string SCHEMA="""
        {
            "type": "object",
            "required": ["Styles"],
            "properties": {
                "Styles": {
                    "type": "array",
                    "minItems": 3,
                    "maxItems": 3,
                    "items": {
                        "type": "object",
                        "required": ["Name", "Description", "Background", "Surface", "Text", "MutedText", "Accent", "AccentText", "Rounding"],
                        "properties": {
                            "Name": {"type": "string"},
                            "Description": {"type": "string"},
                            "Background": {"type": "string"},
                            "Surface": {"type": "string"},
                            "Text": {"type": "string"},
                            "MutedText": {"type": "string"},
                            "Accent": {"type": "string"},
                            "AccentText": {"type": "string"},
                            "Rounding": {"type": "integer"}
                        }
                    }
                }
            }
        }
        """;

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
