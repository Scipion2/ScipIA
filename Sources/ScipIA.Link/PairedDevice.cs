// Lasting keys kept by each side after a pairing.

using System;

namespace ScipIA.Link;

public class PairedComputer
{

    public string Address { get; set; }="";
    public int Port { get; set; }
    public string Name { get; set; }="";
    public string DeviceId { get; set; }="";
    public string Key { get; set; }="";

}

public class PairedDevice
{

    public string Id { get; set; }="";
    public string Name { get; set; }="";
    public string Key { get; set; }="";
    public DateTime Added { get; set; }
    public DateTime LastSeen { get; set; }

}
