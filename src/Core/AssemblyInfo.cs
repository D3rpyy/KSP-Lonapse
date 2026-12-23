// Assembly metadata. Without a version KSP lists the DLL as "Lonapse v0.0.0.0" in KSP.log.
using System.Reflection;

[assembly: AssemblyTitle("Lonapse")]
[assembly: AssemblyProduct("Lonapse")]
// taken from the Version constant, so a release bump only changes LonapseAddon.cs
[assembly: AssemblyVersion(Lonapse.LonapseAddon.Version)]
[assembly: AssemblyFileVersion(Lonapse.LonapseAddon.Version)]
[assembly: AssemblyInformationalVersion(Lonapse.LonapseAddon.Version)]
