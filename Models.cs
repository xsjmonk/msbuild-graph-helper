using System.Collections.Generic;

namespace MSBuildGraphHelper;

public sealed class GraphNodeDto
{
    public string Id { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string ProjectType { get; set; } = "";
    public string Configuration { get; set; } = "";
    public string Platform { get; set; } = "";
    public List<string> Dependencies { get; set; } = new();
    public bool BuildEnabled { get; set; }
    public int TopologicalIndex { get; set; }
    public List<string> SourceFilePaths { get; set; } = new();

    /// <summary>Evaluated $(TargetPath): the primary output (dll, exe, or lib). Empty if unknown.</summary>
    public string TargetPath { get; set; } = "";

    /// <summary>
    /// Every evaluated build input that can change the output (sources, resources, content, none items,
    /// Reference HintPath files). Used by build_solution_project.ps1 for up-to-date checks.
    /// </summary>
    public List<string> BuildInputPaths { get; set; } = new();
}

/// <summary>One assembly's public-surface hash (--mode api-hash).</summary>
public sealed class ApiHashResultDto
{
    public string Path { get; set; } = "";
    public string? Hash { get; set; }
    public string? Error { get; set; }
}

public sealed class ApiHashReportDto
{
    public List<ApiHashResultDto> Results { get; set; } = new();
}

public sealed class ExcludedProjectDto
{
    public string ProjectName { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string Reason { get; set; } = "";
    public List<string> SourceFilePaths { get; set; } = new();
}

public sealed class ProjectSourceFilesEntryDto
{
    public string ProjectName { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string ProjectType { get; set; } = "";
    public string Configuration { get; set; } = "";
    public string Platform { get; set; } = "";
    public List<string> SourceFilePaths { get; set; } = new();
}

/// <summary>
/// Standalone output for --mode source-files: projects and evaluated source paths in a solution.
/// </summary>
public sealed class SolutionSourceFilesDto
{
    public string SolutionPath { get; set; } = "";
    public string? SelectedProjectName { get; set; }
    public string SolutionConfiguration { get; set; } = "";
    public string SolutionPlatform { get; set; } = "";
    public List<ProjectSourceFilesEntryDto> Projects { get; set; } = new();
}

public sealed class SolutionGraphDto
{
    public string SolutionPath { get; set; } = "";
    public string SelectedProjectName { get; set; } = "";
    public string RootNodeId { get; set; } = "";
    public string SolutionConfiguration { get; set; } = "";
    public string SolutionPlatform { get; set; } = "";
    public List<GraphNodeDto> Nodes { get; set; } = new();
    public List<string> BuildOrder { get; set; } = new();
    public List<ExcludedProjectDto> ExcludedProjects { get; set; } = new();
}
