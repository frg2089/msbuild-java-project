using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Shimakaze.Java.Sdk.Tasks;

public sealed class ResolveMavenReferencesTask : Task
{
    private static readonly HttpClient Http = new();

    [Required]
    public ITaskItem[] References { get; set; } = Array.Empty<ITaskItem>();

    public string? SettingsPath { get; set; }

    public string? LocalRepositoryPath { get; set; }

    [Output]
    public ITaskItem[] ResolvedReferences { get; set; } = Array.Empty<ITaskItem>();

    [Output]
    public ITaskItem[] PackReferences { get; set; } = Array.Empty<ITaskItem>();

    public override bool Execute()
    {
        if (References.Length == 0)
            return true;

        var (localRepo, mirrors) = LoadSettings();
        if (!string.IsNullOrWhiteSpace(LocalRepositoryPath))
            localRepo = LocalRepositoryPath!;

        var resolved = new List<ITaskItem>();
        var pack = new List<ITaskItem>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in References)
        {
            var identity = item.ItemSpec;
            var parts = identity.Split(':');
            if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
            {
                Log.LogError($"MavenPackageReference '{identity}' 格式无效，应为 'groupId:artifactId'。");
                return false;
            }

            var version = item.GetMetadata("Version");
            if (string.IsNullOrWhiteSpace(version))
            {
                Log.LogError($"MavenPackageReference '{identity}' 缺少必填的 Version 元数据。");
                return false;
            }

            var groupId = parts[0].Trim();
            var artifactId = parts[1].Trim();

            var repo = item.GetMetadata("Repository");
            if (string.IsNullOrWhiteSpace(repo))
                repo = "Central";

            var repoUrl = ResolveRepositoryUrl(repo, mirrors);
            var allowInsecureHttp = string.Equals(item.GetMetadata("AllowInsecureHttp"), "true", StringComparison.OrdinalIgnoreCase);
            if (repoUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !allowInsecureHttp)
            {
                Log.LogError($"MavenPackageReference '{identity}' 使用了不安全的 http:// 仓库 ({repoUrl})，如需允许请显式设置 AllowInsecureHttp=\"true\"。");
                return false;
            }

            var filename = item.GetMetadata("ArtifactFilename");
            var shouldPack = !string.Equals(item.GetMetadata("Pack"), "false", StringComparison.OrdinalIgnoreCase);

            if (!ResolveArtifactRecursive(groupId, artifactId, version, repoUrl, filename, shouldPack, localRepo, mirrors, visited, resolved, pack))
                return false;
        }

        ResolvedReferences = [.. resolved];
        PackReferences = [.. pack];
        return true;
    }

    private bool ResolveArtifactRecursive(
        string groupId,
        string artifactId,
        string version,
        string repoUrl,
        string? customFilename,
        bool shouldPack,
        string localRepo,
        List<(string MirrorOf, string Url)> mirrors,
        HashSet<string> visited,
        List<ITaskItem> resolved,
        List<ITaskItem> pack)
    {
        var key = $"{groupId}:{artifactId}:{version}";
        if (!visited.Add(key))
            return true;

        var groupPath = groupId.Replace('.', '/');
        var filename = string.IsNullOrWhiteSpace(customFilename) ? $"{artifactId}-{version}.jar" : customFilename!;
        var targetDir = Path.Combine(localRepo, groupId.Replace('.', Path.DirectorySeparatorChar), artifactId, version);
        var targetFile = Path.Combine(targetDir, filename);

        if (!DownloadIfMissing($"{repoUrl.TrimEnd('/')}/{groupPath}/{artifactId}/{version}/{filename}", targetFile))
            return false;

        var refItem = new TaskItem(targetFile);
        resolved.Add(refItem);
        if (shouldPack)
            pack.Add(refItem);

        var pomFilename = $"{artifactId}-{version}.pom";
        var pomFile = Path.Combine(targetDir, pomFilename);
        if (!DownloadIfMissing($"{repoUrl.TrimEnd('/')}/{groupPath}/{artifactId}/{version}/{pomFilename}", pomFile, optional: true))
            return true;

        if (!File.Exists(pomFile))
            return true;

        try
        {
            var doc = XDocument.Load(pomFile);
            var root = doc.Root;
            if (root is null)
                return true;

            var ns = root.Name.Namespace;
            var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["project.groupId"] = groupId,
                ["project.artifactId"] = artifactId,
                ["project.version"] = version
            };

            var propsElem = root.Element(ns + "properties");
            if (propsElem is not null)
            {
                foreach (var p in propsElem.Elements())
                    props[p.Name.LocalName] = p.Value.Trim();
            }

            var depsElem = root.Element(ns + "dependencies");
            if (depsElem is not null)
            {
                foreach (var dep in depsElem.Elements(ns + "dependency"))
                {
                    var scope = dep.Element(ns + "scope")?.Value?.Trim();
                    if (!string.IsNullOrEmpty(scope) &&
                        !string.Equals(scope, "compile", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(scope, "runtime", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var optional = dep.Element(ns + "optional")?.Value?.Trim();
                    if (string.Equals(optional, "true", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var depGroup = ResolveProps(dep.Element(ns + "groupId")?.Value?.Trim(), props);
                    var depArtifact = ResolveProps(dep.Element(ns + "artifactId")?.Value?.Trim(), props);
                    var depVersion = ResolveProps(dep.Element(ns + "version")?.Value?.Trim(), props);

                    if (string.IsNullOrWhiteSpace(depGroup) || string.IsNullOrWhiteSpace(depArtifact) || string.IsNullOrWhiteSpace(depVersion))
                        continue;

                    if (!ResolveArtifactRecursive(depGroup!, depArtifact!, depVersion!, repoUrl, null, shouldPack, localRepo, mirrors, visited, resolved, pack))
                        return false;
                }
            }
        }
        catch (Exception ex)
        {
            Log.LogWarning($"解析 POM 失败 ({pomFile}): {ex.Message}");
        }

        return true;
    }

    private bool DownloadIfMissing(string url, string targetFile, bool optional = false)
    {
        if (File.Exists(targetFile))
            return true;

        Log.LogMessage(MessageImportance.Normal, $"Downloading {url} -> {targetFile}");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
            using var stream = Http.GetStreamAsync(url).GetAwaiter().GetResult();
            using var fs = File.Create(targetFile);
            stream.CopyTo(fs);
            return true;
        }
        catch (Exception ex)
        {
            if (File.Exists(targetFile))
                File.Delete(targetFile);
            if (optional)
                return false;
            Log.LogError($"下载 Maven 制品失败 ({url}): {ex.Message}");
            return false;
        }
    }

    private static string? ResolveProps(string? value, Dictionary<string, string> props)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        var result = value!;
        foreach (var kv in props)
            result = result.Replace($"${{{kv.Key}}}", kv.Value);
        return result;
    }

    private (string LocalRepo, List<(string MirrorOf, string Url)> Mirrors) LoadSettings()
    {
        var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var defaultRepo = Path.Combine(userHome, ".m2", "repository");
        var settingsFile = !string.IsNullOrWhiteSpace(SettingsPath)
            ? SettingsPath!
            : Path.Combine(userHome, ".m2", "settings.xml");

        var mirrors = new List<(string MirrorOf, string Url)>();
        if (!File.Exists(settingsFile))
            return (defaultRepo, mirrors);

        try
        {
            var doc = XDocument.Load(settingsFile);
            var root = doc.Root;
            if (root is null)
                return (defaultRepo, mirrors);

            var ns = root.Name.Namespace;
            var localRepoElem = root.Element(ns + "localRepository");
            if (localRepoElem is not null && !string.IsNullOrWhiteSpace(localRepoElem.Value))
                defaultRepo = localRepoElem.Value.Trim();

            var mirrorsElem = root.Element(ns + "mirrors");
            if (mirrorsElem is not null)
            {
                foreach (var mirror in mirrorsElem.Elements(ns + "mirror"))
                {
                    var mirrorOf = mirror.Element(ns + "mirrorOf")?.Value?.Trim();
                    var url = mirror.Element(ns + "url")?.Value?.Trim();
                    if (!string.IsNullOrWhiteSpace(mirrorOf) && !string.IsNullOrWhiteSpace(url))
                        mirrors.Add((mirrorOf!, url!));
                }
            }
        }
        catch (Exception ex)
        {
            Log.LogWarning($"读取 Maven settings.xml 失败 ({settingsFile}): {ex.Message}");
        }

        return (defaultRepo, mirrors);
    }

    private static string ResolveRepositoryUrl(string repo, List<(string MirrorOf, string Url)> mirrors)
    {
        var repoId = repo.ToLowerInvariant();
        foreach (var (mirrorOf, url) in mirrors)
        {
            var patterns = mirrorOf.Split(',').Select(p => p.Trim().ToLowerInvariant());
            if (patterns.Any(p => p == "*" || p == repoId))
                return url;
        }

        return repo switch
        {
            "Central" => "https://repo1.maven.org/maven2",
            "Google" => "https://dl.google.com/dl/android/maven2",
            _ => repo
        };
    }
}
