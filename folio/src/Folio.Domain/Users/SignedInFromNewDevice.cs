using Folio.Domain.Common;
using Folio.Domain.Visits;

namespace Folio.Domain.Users;

/// <summary>
/// An account signed in from a browser it has not used before, or not for three months.
///
/// <para>Carries what the notice says - the device, the browser, the city and country when the
/// edge named them - so the message reads the same however late the outbox delivers it, and the
/// session id, so "this was not me" can end exactly that session from the notice.</para>
/// </summary>
public sealed record SignedInFromNewDevice(
    UserId UserId, SignInSessionId SessionId, DeviceClass Class, string Device, string? Browser,
    string? City, string? Country, DateTimeOffset OccurredAt) : IDomainEvent;
