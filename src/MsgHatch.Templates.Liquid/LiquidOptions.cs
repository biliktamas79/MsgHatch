using System.Collections.Frozen;
using System.Reflection;
using Fluid;
using Fluid.Values;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// The Fluid options of one payload type, built one time (D209, D210, D362): a limit of 100,000 steps, a limit of
/// 1,000,000 characters of the output (D361) and of a value of <c>assign</c> (D386), the time zone UTC, names that are case-sensitive, an unknown name and an
/// unknown filter as a <see cref="FluidException"/> (D207, D211), the members of the member types of the payload only,
/// and the partials of the template store with no file extension after their names (D363). A member type is each class,
/// record, or struct of the assembly of the payload or of an assembly that the host adds, that the public properties of
/// the payload reach, also as the element type of a collection or the value type of a dictionary (D385). A type of another assembly, for example of the
/// .NET runtime or of a library, is not a member type, so a template cannot read its members.
/// </summary>
/// <typeparam name="TPayload">The payload type.</typeparam>
internal static class LiquidOptions<TPayload>
{
    private const int _outputLimit = 1_000_000;

    /// <summary>
    /// Builds the options with the member types of the assembly of the payload and of the assemblies of the host, and a cache
    /// of the parsed partials with the limit of <see cref="TemplateCacheOptions.MaxEntries"/> (D500).
    /// </summary>
    /// <param name="hostAssemblies">The assemblies that the host adds.</param>
    /// <param name="maxEntries">The limit of the entries of the cache of the parsed partials.</param>
    /// <returns>The options.</returns>
    public static TemplateOptions Create(IReadOnlyCollection<Assembly> hostAssemblies, int maxEntries)
    {
        HashSet<Assembly> assemblies = [typeof(TPayload).Assembly, .. hostAssemblies];
        var memberTypes = new HashSet<Type>();
        AddMemberTypes(typeof(TPayload), assemblies, memberTypes);
        var access = new MemberTypeAccess(memberTypes.ToFrozenSet());
        return new TemplateOptionsBuilder()
            .WithMaxSteps(100_000)
            .WithMaxOutputSize(_outputLimit)
            .WithAssigned(ValueInTheOutputLimit)
            .WithStrictFilters(true)
            .WithTimeZone(TimeZoneInfo.Utc)
            .WithModelNamesComparer(StringComparer.Ordinal)
            .WithUndefined(static (name, _) => throw new FluidException(
                $"Each name of the template must be a property of the payload or a variable of the template. The name {name} is unknown."))
            .WithMemberAccessStrategy(() => access)
            .WithFileProvider(LiquidPartials.Provider)
            .WithTemplateCache(new LiquidPartialCache(maxEntries))
            .WithDefaultFileExtension(string.Empty)
            .Build();
    }

    // Fluid 3 checks the output limit in the filters append, prepend, replace, and join, and in capture, but not in
    // assign, so escape and url_encode can give a longer value (checked facts of phase 64 in the roadmap).
    private static ValueTask<FluidValue> ValueInTheOutputLimit(string name, FluidValue value, TemplateContext context)
    {
        var length = value is StringValue ? value.ToStringValue(context).Length : 0;
        return length > _outputLimit
            ? throw new FluidException($"The value of the variable {name} must have at most {_outputLimit} characters. It has {length}.")
            : ValueTask.FromResult(value);
    }

    private static void AddMemberTypes(Type type, HashSet<Assembly> assemblies, HashSet<Type> memberTypes)
    {
        if (ElementTypeOf(type) is { } element)
        {
            AddMemberTypes(element, assemblies, memberTypes);
        }
        else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
        {
            AddMemberTypes(type.GetGenericArguments()[1], assemblies, memberTypes);
        }
        else if (IsMemberType(type, assemblies) && memberTypes.Add(type))
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                AddMemberTypes(property.PropertyType, assemblies, memberTypes);
            }
        }
    }

    private static Type? ElementTypeOf(Type type) =>
        Nullable.GetUnderlyingType(type)
        ?? (IsEnumerable(type) ? type : type.GetInterfaces().FirstOrDefault(IsEnumerable))?.GetGenericArguments()[0];

    private static bool IsEnumerable(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>);

    private static bool IsMemberType(Type type, HashSet<Assembly> assemblies) =>
        (type.IsClass || (type.IsValueType && !type.IsPrimitive && !type.IsEnum)) && assemblies.Contains(type.Assembly);

    /// <summary>
    /// The member access of the payload (D209). Fluid 3 reads each public member of each type by default, so this
    /// strategy gives the members of a member type only, and the members of each other type are unknown names.
    /// </summary>
    /// <param name="memberTypes">The member types of the payload.</param>
    private sealed class MemberTypeAccess(FrozenSet<Type> memberTypes) : MemberAccessStrategy
    {
        private readonly DefaultMemberAccessStrategy _members = new();

        public override MemberAccessor? GetAccessor(Type type, string name, StringComparer stringComparer) =>
            memberTypes.Contains(type) ? _members.GetAccessor(type, name, stringComparer) : null;

        public override void Register(Type type, string name, MemberAccessor accessor) => _members.Register(type, name, accessor);
    }
}
