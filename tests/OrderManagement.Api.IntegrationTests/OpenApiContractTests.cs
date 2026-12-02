using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using OrderManagement.Api.IntegrationTests.Infrastructure;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>
/// Snapshot of the published OpenAPI document. Any change to the API contract shows up in review as a diff of
/// <c>Snapshots/openapi.v1.json</c>. When it fails, inspect <c>openapi.v1.received.json</c> next to it and, if the
/// change is intended, replace the snapshot with it.
/// </summary>
[Trait("Type", "IntegrationTests")]
public sealed class OpenApiContractTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [Fact(DisplayName = "The OpenAPI document matches the approved snapshot")]
    public async Task TheOpenApiDocument_MatchesTheApprovedSnapshot()
    {
        var document = await Api.CreateClient().GetStringAsync("/openapi/v1.json", Ct);
        var actual = JsonNode.Parse(document)!.ToJsonString(Indented).ReplaceLineEndings("\n") + "\n";

        var snapshot = SnapshotPath("openapi.v1.json");
        var received = SnapshotPath("openapi.v1.received.json");
        var approved = File.Exists(snapshot) ? (await File.ReadAllTextAsync(snapshot, Ct)).ReplaceLineEndings("\n") : null;

        if (approved == actual)
        {
            File.Delete(received);
            return;
        }

        await File.WriteAllTextAsync(received, actual, Ct);
        Assert.Fail($"The OpenAPI document changed. Review {received} and, if intended, copy it over {snapshot}.");
    }

    [Fact(DisplayName = "The OpenAPI document describes the brief's four endpoints")]
    public async Task TheOpenApiDocument_DocumentsTheBriefsEndpoints()
    {
        var document = JsonNode.Parse(await Api.CreateClient().GetStringAsync("/openapi/v1.json", Ct))!;
        var paths = document["paths"]!.AsObject();

        paths["/api/orders"]!["post"].ShouldNotBeNull();
        paths["/api/orders"]!["get"].ShouldNotBeNull();
        paths["/api/orders/{id}"]!["get"].ShouldNotBeNull();
        paths["/api/orders/{id}/cancel"]!["post"].ShouldNotBeNull();
        var idempotencyKey = paths["/api/orders"]!["post"]!["parameters"]!.AsArray()
            .Single(p => p!["name"]!.GetValue<string>() == "Idempotency-Key");
        idempotencyKey!["required"]!.GetValue<bool>().ShouldBeTrue();
        document["components"]!["securitySchemes"]!["Bearer"].ShouldNotBeNull();
    }

    private static string SnapshotPath(string fileName, [CallerFilePath] string sourceFile = "") =>
        Path.Combine(Path.GetDirectoryName(sourceFile)!, "Snapshots", fileName);
}
