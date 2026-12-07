using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace SteambirdsLauncher.Core;

// The Steambirds Quieter plugin (BepInEx). The server does not need it to run, but some fixes live in it
// (the death window, the cargo drop, the location music, the radar and the island mission). Its data files for the server
// (portraits_config.txt and the others) are written only when SteambirdsGameFiles.exe opens the game in export mode.
public static class PluginInfo
{
    public enum Status { NoGame, NoBepInEx, NotInstalled, SameAsBundled, DifferentFromBundled, InstalledNoBundle }

    public sealed class Report
    {
        public Status State { get; init; }
        public string InstalledVersion { get; init; } = "";
        public string BundledVersion { get; init; } = "";
        public bool HasBundled { get; init; }
    }

    public static Report Check(string? gameFolder)
    {
        bool hasBundled = File.Exists(LauncherPaths.BundledPlugin);
        string bundledVersion = hasBundled ? ReadVersion(LauncherPaths.BundledPlugin) ?? "" : "";

        if (!GameInstall.HasGame(gameFolder))
            return new Report { State = Status.NoGame, HasBundled = hasBundled, BundledVersion = bundledVersion };
        if (!GameInstall.HasBepInEx(gameFolder))
            return new Report { State = Status.NoBepInEx, HasBundled = hasBundled, BundledVersion = bundledVersion };

        string installed = GameInstall.InstalledPluginPath(gameFolder!);
        if (!File.Exists(installed))
            return new Report { State = Status.NotInstalled, HasBundled = hasBundled, BundledVersion = bundledVersion };

        string installedVersion = ReadVersion(installed) ?? "";
        Status state = !hasBundled ? Status.InstalledNoBundle
            : SameContent(installed, LauncherPaths.BundledPlugin) ? Status.SameAsBundled
            : Status.DifferentFromBundled;
        return new Report { State = state, InstalledVersion = installedVersion, BundledVersion = bundledVersion, HasBundled = hasBundled };
    }

    // PLAY installs the launcher's plugin by itself when the game has none (BepInEx being there) or an older version.
    // A different build that is not older (the same version, or a newer one copied by "Build plugin.ps1") is kept:
    // only the Install / Update button replaces it.
    public static bool PlayInstalls(Report report) => report.HasBundled && report.State switch
    {
        Status.NotInstalled => true,
        Status.DifferentFromBundled => BundledIsNewer(report),
        _ => false
    };

    // The launcher's version is newer than the installed one (or the installed one has no readable version).
    public static bool BundledIsNewer(Report report)
    {
        if (!Version.TryParse(report.BundledVersion, out Version? bundled)) return false;
        if (!Version.TryParse(report.InstalledVersion, out Version? installed)) return true;
        return bundled > installed;
    }

    // Copies plugin\QuieterPlugin.dll into <game>\BepInEx\plugins (what "Build plugin.ps1" did).
    public static void Install(string gameFolder)
    {
        string target = GameInstall.InstalledPluginPath(gameFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(LauncherPaths.BundledPlugin, target, overwrite: true);
    }

    // Version from the [BepInPlugin(guid, name, version)] attribute, read from the metadata without loading the dll.
    public static string? ReadVersion(string dllPath)
    {
        try
        {
            using var stream = new FileStream(dllPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return null;
            MetadataReader metadata = pe.GetMetadataReader();
            foreach (CustomAttributeHandle handle in metadata.CustomAttributes)
            {
                CustomAttribute attribute = metadata.GetCustomAttribute(handle);
                if (AttributeTypeName(metadata, attribute) != "BepInPlugin") continue;

                BlobReader blob = metadata.GetBlobReader(attribute.Value);
                if (blob.ReadUInt16() != 1) continue; // custom attribute prolog
                blob.ReadSerializedString();          // guid
                blob.ReadSerializedString();          // name
                return blob.ReadSerializedString();   // version
            }
        }
        catch
        {
        }
        return null;
    }

    private static string AttributeTypeName(MetadataReader metadata, CustomAttribute attribute)
    {
        EntityHandle constructor = attribute.Constructor;
        if (constructor.Kind == HandleKind.MemberReference)
        {
            MemberReference member = metadata.GetMemberReference((MemberReferenceHandle)constructor);
            if (member.Parent.Kind == HandleKind.TypeReference)
            {
                TypeReference type = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
                return metadata.GetString(type.Name);
            }
        }
        else if (constructor.Kind == HandleKind.MethodDefinition)
        {
            MethodDefinition method = metadata.GetMethodDefinition((MethodDefinitionHandle)constructor);
            TypeDefinition type = metadata.GetTypeDefinition(method.GetDeclaringType());
            return metadata.GetString(type.Name);
        }
        return "";
    }

    private static bool SameContent(string a, string b)
    {
        try
        {
            var infoA = new FileInfo(a);
            var infoB = new FileInfo(b);
            if (infoA.Length != infoB.Length) return false;
            return Hash(a).SequenceEqual(Hash(b));
        }
        catch
        {
            return false;
        }
    }

    private static byte[] Hash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return SHA256.HashData(stream);
    }
}
