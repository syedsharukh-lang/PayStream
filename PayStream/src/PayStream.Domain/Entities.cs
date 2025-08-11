namespace PayStream.Domain;

public enum TransferStatus { Pending = 0, Submitted = 1, Failed = 2 }

public class Transfer
{
    public int Id { get; set; }
    public string FromAccount { get; set; } = string.Empty;
    public string ToAccount { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public TransferStatus Status { get; set; } = TransferStatus.Pending;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public class IdempotencyKey
{
    public int Id { get; set; }
    public string KeyHash { get; set; } = string.Empty; // SHA-256 of provided key
    public int TransferId { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}