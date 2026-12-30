// Art direction of a generated application, chosen by the user.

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
