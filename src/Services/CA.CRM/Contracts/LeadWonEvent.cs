namespace CA.CRM.Contracts;

public sealed record LeadWonEvent(
    int LeadId,
    string Name,
    decimal Amount,
    int? PartnerId,
    DateTime OccurredAtUtc);
