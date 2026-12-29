using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Build.Execution;
using Microsoft.Build.Graph;

namespace MSBuildGraphHelper;

/// <summary>
/// Collects evaluated source inputs from an already-loaded <see cref="ProjectGraphNode"/>.
/// Uses the same evaluated project instance as ProjectGraph (equivalent to MSBuild -getItem).
/// </summary>
internal static class ProjectEvaluatedSourceFiles
{
    private static readonly string[] CSharpItemTypes = ["Compile"];
    private static readonly string[] CppItemTypes = ["ClCompile", "ClInclude"];

    public static List<string> Collect(ProjectGraphNode node, string projectType)
    {
        var itemTypes = string.Equals(projectType, "Cpp", StringComparison.OrdinalIgnoreCase)
            ? CppItemTypes
            : CSharpItemTypes;

        var instance = node.ProjectInstance;
        var projectDirectory = Path.GetDirectoryName(instance.FullPath) ?? string.Empty;
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var itemType in itemTypes)
        {
            foreach (var item in instance.GetItems(itemType))
            {
                var fullPath = ResolveItemFullPath(item, projectDirectory);
                if (!string.IsNullOrWhiteSpace(fullPath))
                {
                    paths.Add(fullPath);
                }
            }
        }

        return paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Item types that can change a project's output. None/Content/EmbeddedResource are included on purpose:
    // ReSharper ignores None, but a missed input here would skip a needed rebuild.
    private static readonly string[] BuildInputItemTypes =
    [
        "Compile", "ClCompile", "ClInclude", "ResourceCompile", "CustomBuild", "Midl",
        "Content", "EmbeddedResource", "None", "Resource", "Page", "ApplicationDefinition"
    ];

    /// <summary>All evaluated build inputs (sources, resources, content, none) plus Reference HintPath files.</summary>
    public static List<string> CollectBuildInputs(ProjectGraphNode node)
    {
        var instance = node.ProjectInstance;
        var projectDirectory = Path.GetDirectoryName(instance.FullPath) ?? string.Empty;
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var itemType in BuildInputItemTypes)
        {
            foreach (var item in instance.GetItems(itemType))
            {
                var fullPath = ResolveItemFullPath(item, projectDirectory);
                if (!string.IsNullOrWhiteSpace(fullPath))
                {
                    paths.Add(fullPath);
                }
            }
        }

        foreach (var reference in instance.GetItems("Reference"))
        {
            var hintPath = reference.GetMetadataValue("HintPath");
            if (string.IsNullOrWhiteSpace(hintPath))
            {
                continue;
            }

            var fullPath = Path.IsPathRooted(hintPath)
                ? Path.GetFullPath(hintPath)
                : Path.GetFullPath(Path.Combine(projectDirectory, hintPath));
            paths.Add(fullPath);
        }

        return paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Evaluated $(TargetPath) as a full path, or empty when MSBuild did not define it.</summary>
    public static string CollectTargetPath(ProjectGraphNode node)
    {
        var instance = node.ProjectInstance;
        var targetPath = instance.GetPropertyValue("TargetPath");
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            return string.Empty;
        }

        var projectDirectory = Path.GetDirectoryName(instance.FullPath) ?? string.Empty;
        return Path.IsPathRooted(targetPath)
            ? Path.GetFullPath(targetPath)
            : Path.GetFullPath(Path.Combine(projectDirectory, targetPath));
    }

    private static string ResolveItemFullPath(ProjectItemInstance item, string projectDirectory)
    {
        var fullPathMetadata = item.GetMetadataValue("FullPath");
        if (!string.IsNullOrWhiteSpace(fullPathMetadata))
        {
            return Path.GetFullPath(fullPathMetadata);
        }

        var include = item.EvaluatedInclude;
        if (string.IsNullOrWhiteSpace(include))
        {
            return string.Empty;
        }

        if (Path.IsPathRooted(include))
        {
            return Path.GetFullPath(include);
        }

        return Path.GetFullPath(Path.Combine(projectDirectory, include));
    }
}
