using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscManagedLoadObservationV3Fixtures
{
    public static void Run()
    {
        using JsonDocument positive = Parse(Document("\"activityId\":\"4a0f4e62-bf07-4c41-93c0-7de1a531f76d\",\"relatedActivityId\":null"));
        CSharpHlsCscManagedLoadObservationV3.Validate(positive.RootElement);

        using JsonDocument nullIds = Parse(Document("\"activityId\":null,\"relatedActivityId\":null"));
        CSharpHlsCscManagedLoadObservationV3.Validate(nullIds.RootElement);

        Refuse(Document("\"activityId\":\"4A0F4E62-BF07-4C41-93C0-7DE1A531F76D\",\"relatedActivityId\":null"));
        Refuse(Document("\"activityId\":\"not-a-guid\",\"relatedActivityId\":null"));
        Refuse(Document("\"activityId\":\"00000000-0000-0000-0000-000000000000\",\"relatedActivityId\":null"));
        Refuse(Document("\"activityId\":null"));
        Refuse(Document("\"activityId\":null,\"relatedActivityId\":null,\"unexpected\":true"));
        Refuse(Document("\"activityId\":null,\"relatedActivityId\":null", eventId: 293));
    }

    private static string Document(string activityProperties, int eventId = 291) =>
        "{\"schema\":\"circuitweave.csc-managed-assembly-load-observation/v3\",\"binderEvents\":[{" +
        "\"eventId\":" + eventId + ",\"eventName\":\"AssemblyLoadStop\",\"payloadNames\":[],\"payloadValues\":[]," +
        activityProperties + "}]}";

    private static JsonDocument Parse(string json) => JsonDocument.Parse(json);

    private static void Refuse(string json)
    {
        using JsonDocument document = Parse(json);
        try
        {
            CSharpHlsCscManagedLoadObservationV3.Validate(document.RootElement);
        }
        catch (InvalidDataException)
        {
            return;
        }
        throw new InvalidOperationException("Malformed v3 observation unexpectedly passed validation.");
    }
}
