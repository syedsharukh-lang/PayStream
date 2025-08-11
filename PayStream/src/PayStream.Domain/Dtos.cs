namespace PayStream.Domain;

public record TransferCreateDto(string FromAccount, string ToAccount, decimal Amount, string Currency);