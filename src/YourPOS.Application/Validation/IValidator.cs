namespace YourPOS.Application.Validation;

/// <summary>
/// Structural validation for a command or query (ARCHITECTURE §9.2): synchronous, no database access, and
/// language-neutral — it records error <b>codes</b> per field, never display text (§11.6). Several validators may
/// exist for one request type; ValidationBehavior runs them all and fails with one Validation error.
/// Registered automatically by assembly scanning.
/// </summary>
public interface IValidator<in T>
{
    void Validate(T instance, ValidationErrors errors);
}
