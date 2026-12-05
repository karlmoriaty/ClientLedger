using ClientLedger.Foundation.Platform;

namespace ClientLedger.Modules.Notes.Domain;

public sealed record Note
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string Body { get; init; } = string.Empty;

    public string Owner { get; init; } = string.Empty;

    public DateTimeOffset CreatedUtc { get; init; }

    public DateTimeOffset UpdatedUtc { get; init; }

    public string UpdatedText => Formats.Moment(UpdatedUtc);
}