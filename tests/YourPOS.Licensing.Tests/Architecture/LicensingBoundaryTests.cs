using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace YourPOS.Licensing.Tests.Architecture;

/// <summary>
/// LICENSING.md §10.2 and §13 test 42: the shipped licensing assembly verifies but cannot sign, and references no
/// other YourPOS assembly (D4).
/// <para>
/// Phase 1 heuristic (Phase 15 hardens it with an IL scan of call sites such as <c>Ed25519Signer.Init(true, …)</c>
/// and extends it to the Desktop publish output):
/// </para>
/// <list type="number">
/// <item>The metadata string heap of the assembly file contains none of the known private-key / signing API names.
/// Referenced type and member names are stored there, so this catches usage, not only declarations.</item>
/// <item>No declared type or member is named like a signing operation (<c>Sign</c>, <c>SignLicense</c>,
/// <c>GenerateSignature</c>, ...) or mentions a private key. <c>Signature</c>, <c>Signal</c> and <c>Verify…</c>
/// names are allowed.</item>
/// </list>
/// </summary>
public sealed partial class LicensingBoundaryTests
{
    /// <summary>Private-key and signing API names from LICENSING.md §10.2 plus the BCL signing members.</summary>
    private static readonly string[] ForbiddenMetadataNames =
    [
        "Ed25519PrivateKeyParameters",
        "Ed25519KeyPairGenerator",
        "PrivateKeyFactory",
        "Pkcs8Generator",
        "GenerateSignature",
        "SignData",
        "SignHash",
        "ImportPkcs8PrivateKey",
        "ImportEncryptedPkcs8PrivateKey",
        "ExportPkcs8PrivateKey",
        "ImportECPrivateKey",
        "ImportRSAPrivateKey",
    ];

    private const BindingFlags AllDeclared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static Assembly LicensingAssembly => typeof(YourPOS.Licensing.AssemblyMarker).Assembly;

    [Fact]
    public void LicensingAssembly_ReferencesNoYourPosAssembly()
        => LicensingAssembly.GetReferencedAssemblies()
            .Select(name => name.Name!)
            .Where(name => name == "YourPOS" || name.StartsWith("YourPOS.", StringComparison.Ordinal))
            .ShouldBeEmpty("YourPOS.Licensing must not reference another YourPOS assembly (D4).");

    [Fact]
    public void LicensingAssembly_MetadataContainsNoSigningApiNames()
    {
        var metadata = File.ReadAllBytes(LicensingAssembly.Location);

        ForbiddenMetadataNames
            .Where(name => Contains(metadata, Encoding.UTF8.GetBytes(name)))
            .ShouldBeEmpty("YourPOS.Licensing may verify signatures but must never sign (LICENSING.md §10.2).");
    }

    [Fact]
    public void LicensingAssembly_DeclaresNoSigningOrPrivateKeyMembers()
        => SigningLikeNames(LoadableTypes(LicensingAssembly))
            .ShouldBeEmpty("Signing code belongs only in YourPOS.LicenseManager (LICENSING.md §10.2).");

    [Fact]
    public void SigningLikeNames_DetectsSigningAndIgnoresVerification()
        => SigningLikeNames([typeof(SigningSample)])
            .ShouldBe(["SigningSample.Sign", "SigningSample.SignLicense", "SigningSample.GenerateSignature", "SigningSample.privateKey"], ignoreOrder: true);

    private static List<string> SigningLikeNames(IEnumerable<Type> types)
    {
        var findings = new List<string>();
        foreach (var type in types)
        {
            if (IsSigningLike(type.Name))
            {
                findings.Add(type.FullName ?? type.Name);
            }

            foreach (var member in type.GetMembers(AllDeclared))
            {
                if (IsSigningLike(member.Name))
                {
                    findings.Add($"{type.Name}.{member.Name}");
                }

                if (member is MethodBase method)
                {
                    findings.AddRange(method.GetParameters()
                        .Where(parameter => parameter.Name is not null && IsSigningLike(parameter.Name))
                        .Select(parameter => $"{type.Name}.{parameter.Name}"));
                }
            }
        }

        return findings.Distinct(StringComparer.Ordinal).ToList();
    }

    private static bool IsSigningLike(string name)
        => SigningName().IsMatch(name)
           || name.Contains("PrivateKey", StringComparison.OrdinalIgnoreCase)
           || name.Contains("GenerateSignature", StringComparison.Ordinal)
           || name.Contains("CreateSignature", StringComparison.Ordinal)
           || (name.EndsWith("Signer", StringComparison.Ordinal) && !name.Contains("Verif", StringComparison.Ordinal));

    /// <summary>"Sign" at a word start that is not followed by a lower-case letter: Sign, SignLicense, TrySign, SignAsync.</summary>
    [GeneratedRegex(@"(^|[a-z_<])Sign(?![a-z])")]
    private static partial Regex SigningName();

    private static IEnumerable<Type> LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;

#pragma warning disable CA1822, IDE0060 // members exist only to be found by reflection
    private sealed class SigningSample
    {
        public void Sign() { }

        public void SignLicense() { }

        public void GenerateSignature() { }

        public void Load(byte[] privateKey) { }

        public bool VerifySignature(byte[] signature) => signature.Length > 0;

        public void NormalizeSignal(string signal) { }

        public bool IsSigned() => false;
    }
#pragma warning restore CA1822, IDE0060
}
