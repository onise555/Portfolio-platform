using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Folio.Infrastructure.Persistence;

public static class PersistExtra
{
    public static readonly ValueConverter<WebUrl, string> Url =
        new ValueConverter<WebUrl, string>(v => v.Value, v => WebUrl.Create(v).Value);

    /// <summary>
    /// Optional variants. EF can null-wrap a non-nullable converter at runtime, but the
    /// generic overload then binds with mismatched nullability and the compiler warns.
    /// Declaring the optional shape explicitly keeps the build warning-free and states
    /// the intent: absent means absent, not empty string.
    /// </summary>
    public static readonly ValueConverter<WebUrl?, string?> UrlOptional =
        new ValueConverter<WebUrl?, string?>(
            v => v == null ? null : v.Value,
            v => v == null ? null : WebUrl.Create(v).Value);

    public static readonly ValueConverter<ClientRef, string> Client =
        new ValueConverter<ClientRef, string>(v => v.Name, v => new ClientRef(v));

    public static readonly ValueConverter<ClientRef?, string?> ClientOptional =
        new ValueConverter<ClientRef?, string?>(
            v => v == null ? null : v.Name,
            v => v == null ? null : new ClientRef(v));
}
