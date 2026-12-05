namespace ObeAunQa.Modules.Accreditation.Application;

// A failed synchronous call to the AI service from an Accreditation endpoint. Kept separate from the shared
// AiServiceException so this module's handler never changes how other modules report AI errors.
public sealed class AccreditationAiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
