// A model that ScipIA can install, and the reason to advise it.

using System;
using System.Collections.Generic;
using System.IO;
using ScipIA.Core.Network;

namespace ScipIA.Core.Engine;

// ActiveShare is the part of the file read for each token: all of it for a dense model, a little for a mixture of experts
public record ModelOffer(string Id,string Family,string DisplayName,string Usage,int Quality,double ActiveShare,InstallFile Source);

public class ModelAdvice
{

    public required ModelOffer Offer { get; init; }

    // Conseillé, Plus puissant or Plus rapide
    public required string Role { get; init; }
    public bool IsInstalled { get; set; }

    // Estimated tokens per second
    public double Speed { get; set; }

    public string GetSpeedText()
    {

        return Speed>=ModelAdvisor.FAST_SPEED?"rapide":Speed>=ModelAdvisor.COMFORT_SPEED?"vitesse correcte":"lent";

    }
    // Describes the estimate without a figure, which would look more precise than it is.

}
