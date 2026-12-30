// Computer played by a script.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using ScipIA.Link;

namespace ScipIA.Phone.Tests;

public class ScriptedDesk : ILinkDesk
{

    public LinkState State { get; set; }=new LinkState();
    public List<LinkMessage> Messages { get; }=new List<LinkMessage>();
    public List<LinkCommand> Commands { get; }=new List<LinkCommand>();
    public byte[] Update { get; }=RandomNumberGenerator.GetBytes(1000000);
    public bool IsDamaged { get; set; }

    public Task<LinkState> GetStateAsync()
    {

        return Task.FromResult(State);

    }
    // Returns the prepared state.

    public Task<List<LinkMessage>> GetMessagesAsync()
    {

        return Task.FromResult(new List<LinkMessage>(Messages));

    }
    // Returns the prepared conversation.

    public Task<LinkReply> GetReplyAsync(LinkCommand Command)
    {

        Commands.Add(Command);

        if(Command.Name==LinkCommand.MODEL)
            throw new InvalidOperationException("ScipIA travaille déjà.");

        if(Command.Name==LinkCommand.FILE)
            return Task.FromResult(new LinkReply { Text="// Round of the game.\nusing System;\n\nnamespace ProjetBuzzer;\n\npublic class Round\n{\n\n    public int Number { get; set; }\n\n}" });

        if(Command.Name==LinkCommand.UPDATE)
        {

            int Position=int.Parse(Command.GetValue("position"));

            return Task.FromResult(new LinkReply { Text=Convert.ToBase64String(Update[Position..Math.Min(Update.Length,Position+393216)]),FileSize=Update.Length,FileHash=IsDamaged?new string('0',64):Convert.ToHexString(SHA256.HashData(Update)) });

        }

        if(Command.Name==LinkCommand.PARTS)
            return Task.FromResult(new LinkReply { Parts=[new LinkPart { Name="Compilateur C",Detail="absent" },new LinkPart { Name="Modèle Qwen3.8 27B",Detail="absent",InstallId="puissant",SizeText="17,7 Go" }] });

        return Task.FromResult(new LinkReply { Text="Fait." });

    }
    // Records the command and answers.

}
