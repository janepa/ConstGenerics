using System;
using Microsoft.Build.Framework;

namespace ConstGenerics;

/// <summary>Adds the plugin to the Rider that runs the build, and says what the user has to do before it runs.</summary>
public sealed class AddRiderPlugin : ITask
{
    public IBuildEngine? BuildEngine { get; set; }

    public ITaskHost? HostObject { get; set; }

    /// <summary>The folder <c>rider</c> in the package.</summary>
    [Required]
    public string Plugins { get; set; } = "";

    /// <summary>Empty if there is nothing to do.</summary>
    [Output]
    public string Advice { get; set; } = "";

    public bool Execute()
    {
        try
        {
            Advice = RiderPlugin.Add(Plugins, Environment.GetEnvironmentVariable);
        }
        catch (Exception e)
        {
            Log.Write("FAILED to add the plugin to Rider: " + e);
            Advice = $"ConstGenerics needs its plugin in Rider, but couldn't add it: {e.Message}";
        }

        return true;
    }
}
