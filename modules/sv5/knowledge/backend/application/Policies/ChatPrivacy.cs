using System.Text.Json;
using System.Text.Json.Nodes;
namespace ObeAunQa.Modules.Knowledge.Application;

/// <summary>
/// Removes personal and security fields from tool results before they reach the language model, at any depth.
/// Identifiers the agent needs to chain tools (programId, versionId, courseId, offeringId, ...) are kept;
/// account ids are not, because the agent never needs to address a person's account.
/// </summary>
public static class ChatPrivacy
{
    private static readonly HashSet<string> Hidden = new(StringComparer.OrdinalIgnoreCase)
    {
        "email", "phone", "phoneNumber", "mobile", "dateOfBirth", "birthDate", "birthday", "address", "homeAddress",
        "nationalId", "citizenId", "identityNumber", "idCardNumber", "passport", "bankAccount",
        "password", "passwordHash", "token", "refreshToken", "secret", "apiKey",
        "userId", "ownerUserId", "advisorUserId", "createdBy", "updatedBy", "submittedBy", "publishedBy", "disabledBy",
    };

    public static bool IsHidden(string property) => Hidden.Contains(property);

    public static JsonElement Sanitize(JsonElement value)
    {
        var node = JsonNode.Parse(value.GetRawText());
        Strip(node);
        return JsonSerializer.SerializeToElement(node);
    }

    private static void Strip(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).Where(IsHidden).ToArray()) obj.Remove(key);
                foreach (var property in obj) Strip(property.Value);
                break;
            case JsonArray array:
                foreach (var item in array) Strip(item);
                break;
        }
    }
}
