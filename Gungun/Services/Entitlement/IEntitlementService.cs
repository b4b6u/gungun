namespace Gungun.Services.Entitlement;

/// <summary>
/// What the app is allowed to do. Gungun ships one build with every feature included, so this
/// answers "yes" to everything. It stays a seam rather than a constant because the feature code
/// asks it questions, and keeping the question keeps the answer testable.
/// </summary>
internal interface IEntitlementService
{
    bool IsPro { get; }
}

internal static class Entitlements
{
    /// <summary>One per process: every feature is on for everyone, with no key and no network.</summary>
    internal static IEntitlementService Current { get; } = new OpenEntitlementService();
}

internal sealed class OpenEntitlementService : IEntitlementService
{
    public bool IsPro => true;
}
