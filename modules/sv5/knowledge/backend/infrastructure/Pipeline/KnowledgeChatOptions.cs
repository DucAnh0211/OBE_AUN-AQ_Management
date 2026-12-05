namespace ObeAunQa.Modules.Knowledge.Infrastructure;

/// <summary>Chat quota per account. Override with CHAT_RATE_LIMIT_PER_MINUTE.</summary>
public sealed class KnowledgeChatOptions
{
    public const string RateLimitPolicy = "chat-per-account";
    public const string ThreadRateLimitPolicy = "chat-threads-per-account";
    public int RequestsPerMinute { get; set; } = 10;
    /// <summary>Questions one account may have queued or running at once, over all its conversations.</summary>
    public int MaxInFlight { get; set; } = 2;

    public static string LimitMessage(int perMinute, int? retryAfterSeconds = null) =>
        $"Bạn đang hỏi hơi nhanh một chút 😊 Mỗi tài khoản được gửi tối đa {perMinute} câu hỏi mỗi phút để hệ thống phục vụ mọi người ổn định. "
        + (retryAfterSeconds is > 0 ? $"Bạn chờ khoảng {retryAfterSeconds} giây rồi hỏi tiếp nhé." : "Bạn chờ một lát rồi hỏi tiếp nhé.");

    public static string BusyMessage(int maxInFlight) =>
        $"Mình đang xử lý {maxInFlight} câu hỏi khác của bạn ở các cuộc trò chuyện khác. Bạn chờ các câu đó trả lời xong rồi hỏi tiếp nhé 😊";
}
