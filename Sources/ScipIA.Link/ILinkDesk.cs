// What the link expects from ScipIA on the computer.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ScipIA.Link;

public interface ILinkDesk
{

    // Returns the current situation of ScipIA
    Task<LinkState> GetStateAsync();

    // Returns the recent conversation
    Task<List<LinkMessage>> GetMessagesAsync();

    // Does what the phone asks, exactly as a click in the window
    Task<LinkReply> GetReplyAsync(LinkCommand Command);

}
