// Envelope of every message, in both directions.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ScipIA.Link;

public class LinkFrame
{

    // Only one of these is filled in each frame, an empty frame is a sign of life
    public LinkState? State { get; set; }
    public List<LinkMessage>? Messages { get; set; }
    public LinkCommand? Command { get; set; }
    public LinkReply? Reply { get; set; }
    public LinkWelcome? Welcome { get; set; }
    public LinkHello? Hello { get; set; }

}

public class LinkHello
{

    public string DeviceName { get; set; }="";

}

public class LinkWelcome
{

    // Filled only by a pairing: the lasting identity and key of the phone
    public string DeviceId { get; set; }="";
    public string Key { get; set; }="";
    public string ComputerName { get; set; }="";

}

// Written at compile time: the phone build removes what reflection would need
[JsonSerializable(typeof(LinkFrame))]
[JsonSerializable(typeof(PairedComputer))]
[JsonSerializable(typeof(List<PairedDevice>))]
public partial class LinkJson : JsonSerializerContext
{
}
