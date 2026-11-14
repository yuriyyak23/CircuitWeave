using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

if (args.Length != 1)
    throw new ArgumentException("Supply a CircuitWeave-produced studio.project.json path.");
var loader = new StudioWorkspaceLoader();
var imported = await loader.OpenAsync(Path.GetFullPath(args[0]));
if (!imported.Success || imported.Value is null)
    throw new InvalidDataException("Real Studio consumer refused producer bundle: " + imported.Error);

var session = imported.Value;
if (session.Project.SchemaVersion != StudioContractVersions.Project ||
    session.Project.DefaultGraphArtifactId != "hwir" ||
    session.Project.ProjectId != "synthetic-scalar" ||
    session.Graph.Trust != StudioDocumentTrust.StructuralOnly ||
    session.Graph.TopModuleId != "module:scalar_demo" ||
    !session.Graph.Nodes.Any(n => n.Id == "hwir:scalar_demo:sum") ||
    session.SourceMap?.SchemaVersion != StudioContractVersions.SourceMap ||
    session.SourceMap.Mappings.Count != 0 ||
    session.Artifacts.Count != 3 ||
    !session.Artifacts.All(a => a.HasDeclaredDigest))
    throw new InvalidDataException("Producer/consumer v1 contract or proof boundary drifted.");

Console.WriteLine("Actual CircuitWeave-Studio importer PASS: pinned consumer, candidate-only HWIR, verified file hashes; no RTL proof.");
