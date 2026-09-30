using System.Reflection;
using System.Runtime.CompilerServices;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>Money is never floating point (CLAUDE.md §30, §31): Domain and Application declare no float/double state.</summary>
public sealed class MoneyTypeTests
{
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static TheoryData<string> Assemblies => ["YourPOS.Domain", "YourPOS.Application"];

    [Theory]
    [MemberData(nameof(Assemblies))]
    public void Assembly_DeclaresNoFloatingPointFieldsOrProperties(string assemblyName)
    {
        var assembly = assemblyName == "YourPOS.Domain" ? SourceAssemblies.Domain : SourceAssemblies.Application;

        FloatingPointMembers(SourceAssemblies.LoadableTypes(assembly))
            .ShouldBeEmpty($"{assemblyName} must use decimal, never float/double.");
    }

    [Fact]
    public void FloatingPointMembers_DetectsFieldsAndProperties()
        => FloatingPointMembers([typeof(FloatingPointSample)]).Count.ShouldBe(3);

    private static List<string> FloatingPointMembers(IEnumerable<Type> types)
        => types
            .Where(type => !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)) // async state machines, closures
            .SelectMany(type => type.GetFields(Declared)
                .Where(field => !field.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)) // property backing fields
                .Select(field => (type, name: field.Name, memberType: field.FieldType))
                .Concat(type.GetProperties(Declared).Select(property => (type, name: property.Name, memberType: property.PropertyType))))
            .Where(member => IsFloatingPoint(member.memberType))
            .Select(member => $"{member.type.FullName}.{member.name} ({member.memberType.Name})")
            .ToList();

    private static bool IsFloatingPoint(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? (type.IsArray ? type.GetElementType()! : type);
        return underlying == typeof(float) || underlying == typeof(double) || underlying == typeof(Half);
    }

#pragma warning disable CS0169, CS0649, IDE0044, IDE0051 // sample members exist only to be found by reflection
    private sealed class FloatingPointSample
    {
        private double _total;
        private readonly decimal _fine;

        public float? Rate { get; set; }

        public double[] Amounts { get; } = [];

        public decimal Money => _fine;
    }
#pragma warning restore CS0169, CS0649, IDE0044, IDE0051
}
