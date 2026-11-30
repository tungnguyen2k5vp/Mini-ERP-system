namespace MiniErp.Application.Assistant;

public sealed class AssistantSettings
{
    public bool Enabled { get; set; }
    public string? Endpoint { get; set; }
    public string? ApiKey { get; set; }
    public string? Model { get; set; }
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxInputBytes { get; set; } = 16_384;
    public int MaxInputTokens { get; set; } = 20_000;
    public int MaxCompletionTokens { get; set; } = 600;
    public int UserCallsPerDay { get; set; } = 10;
    public int GlobalCallsPerDay { get; set; } = 100;
    public int UserCallsPerMinute { get; set; } = 2;
    public decimal InputUsdPerMillion { get; set; }
    public decimal OutputUsdPerMillion { get; set; }
    public decimal UserDailyBudgetUsd { get; set; }
    public decimal GlobalDailyBudgetUsd { get; set; }

    public bool Configured => Uri.TryCreate(Endpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
        Endpoint is { Length: <= 2048 } && Endpoint.IndexOfAny(['?', '#', '\\']) == -1 && !Endpoint.Any(char.IsWhiteSpace) &&
        SafeHeader(ApiKey, 512) && SafeHeader(Model, 128);

    public bool IsValid() => !Enabled || (Configured && TimeoutSeconds is >= 15 and <= 60 && MaxInputBytes is >= 1024 and <= 24_576 &&
        MaxInputTokens >= MaxInputBytes + 512 && MaxInputTokens <= 32_768 && MaxCompletionTokens is >= 64 and <= 1024 &&
        UserCallsPerDay is >= 1 and <= 1_000 && GlobalCallsPerDay >= UserCallsPerDay && GlobalCallsPerDay <= 10_000 &&
        UserCallsPerMinute >= 1 && UserCallsPerMinute <= UserCallsPerDay &&
        InputUsdPerMillion is > 0 and <= 10_000 && OutputUsdPerMillion is > 0 and <= 10_000 &&
        UserDailyBudgetUsd >= ReservedCostUsd && GlobalDailyBudgetUsd >= UserDailyBudgetUsd && GlobalDailyBudgetUsd <= 100_000);

    public decimal ReservedCostUsd => CostUsd(MaxInputTokens, MaxCompletionTokens);

    public decimal CostUsd(long input, long output) =>
        decimal.Ceiling((input * InputUsdPerMillion + output * OutputUsdPerMillion) * 100m) / 100_000_000m;

    private static bool SafeHeader(string? value, int maximum) => value is { Length: > 0 } && value.Length <= maximum &&
        value.All(c => c is >= '!' and <= '~');
}
