namespace YourPOS.Domain.Partners;

/// <summary>Length limits of partner contact fields (DATABASE §3.3). Format checks (phone, email) are Application validation.</summary>
public static class ContactLimits
{
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 32;
    public const int EmailMaxLength = 254;
    public const int NotesMaxLength = 2000;
}
