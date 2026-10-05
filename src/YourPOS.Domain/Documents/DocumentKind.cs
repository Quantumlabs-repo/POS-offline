namespace YourPOS.Domain.Documents;

/// <summary>Numbered document kinds; one gapless <c>document_counters</c> row each (DATABASE §6, U2).</summary>
public enum DocumentKind
{
    Sale,
    Return,
    Purchase,
}
