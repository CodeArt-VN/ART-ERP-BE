namespace CA.MasterData.Contracts;

public sealed record PartnerUpdatedV1(
    int PartnerId,
    string Code,
    string Name,
    bool IsCustomer,
    bool IsVendor,
    bool IsCarrier,
    DateTime OccurredAtUtc);
