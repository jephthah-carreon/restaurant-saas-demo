using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Demo.Api.Errors;
using Demo.Api.Tenancy;
using Demo.Platform.Text;

namespace Demo.Api.Text;

/// <summary>
/// Free text a member types in the back office. In a visitor's own restaurant it keeps to the demo's rules (D21.1 (2)):
/// this long at most, and without links, contact details, markup or bad language. Other restaurants keep the field's own rules.
/// </summary>
/// <param name="what">What the field asks for, such as "a name".</param>
/// <param name="maxLength">The longest it can be there.</param>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class VisitorTextAttribute(string what, int maxLength = SharedText.MaxLength) : Attribute
{
    public string What { get; } = what;

    public int MaxLength { get; } = maxLength;

    /// <summary>A field for a long number, which reads like a phone number.</summary>
    public bool IsNumber { get; init; }
}

/// <summary>Holds what is sent to a visitor's own restaurant to <see cref="VisitorTextAttribute"/>, wherever in the request it stands.</summary>
internal sealed class VisitorTextFilter(ITextFilter filter) : IEndpointFilter
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> _properties = new();

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (!HostResolutionMiddleware.IsPrivate(context.HttpContext))
        {
            return next(context);
        }

        var errors = new Dictionary<string, string[]>();
        foreach (var argument in context.Arguments)
        {
            if (argument is not null && IsRequest(argument.GetType()))
            {
                Check(argument, "", errors);
            }
        }

        return errors.Count == 0 ? next(context) : ValueTask.FromResult<object?>(ApiProblems.Validation(errors));
    }

    /// <summary>The API's own request bodies; everything else an endpoint takes is a service.</summary>
    private static bool IsRequest(Type type) =>
        type.Assembly == typeof(VisitorTextFilter).Assembly && type.IsPublic && type.Name.EndsWith("Request", StringComparison.Ordinal);

    private void Check(object request, string path, Dictionary<string, string[]> errors)
    {
        foreach (var property in _properties.GetOrAdd(request.GetType(), type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)))
        {
            var field = path + property.Name;
            switch (property.GetValue(request))
            {
                case string text:
                    if (property.GetCustomAttribute<VisitorTextAttribute>() is { } rule && Problem(text, rule) is { } problem)
                    {
                        errors[field] = [problem];
                    }

                    break;
                case IEnumerable many:
                    foreach (var (index, item) in many.Cast<object?>().Index())
                    {
                        if (item is not null && IsRequest(item.GetType()))
                        {
                            Check(item, $"{field}[{index}].", errors);
                        }
                    }

                    break;
                case { } one when IsRequest(one.GetType()):
                    Check(one, field + ".", errors);
                    break;
            }
        }
    }

    /// <summary>What is wrong with the text; the endpoint itself says whether a blank one is.</summary>
    private string? Problem(string text, VisitorTextAttribute rule) =>
        string.IsNullOrWhiteSpace(text)
        || (rule.IsNumber && filter.Check(text).Problem is TextProblem.ContactDetails && !text.Contains('@', StringComparison.Ordinal))
            ? null
            : SharedText.Check(filter, text, rule.What, rule.MaxLength, SharedText.Demo).Error;
}
