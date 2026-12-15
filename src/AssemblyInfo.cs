using System.Reflection;

[assembly: AssemblyTitle("KOT Windows")]
[assembly: AssemblyProduct("KOT Windows")]
[assembly: AssemblyVersion(KOT.ReleaseInfo.FileVersion)]
[assembly: AssemblyFileVersion(KOT.ReleaseInfo.FileVersion)]
[assembly: AssemblyInformationalVersion(KOT.ReleaseInfo.Version)]

namespace KOT {
  internal static class ReleaseInfo {
    public const string Version="1.1.1";
    public const string FileVersion=Version+".0";
  }
}
