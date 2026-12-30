// Settings of one model, editable in catalogue.json.

using System;
using System.Collections.Generic;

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
