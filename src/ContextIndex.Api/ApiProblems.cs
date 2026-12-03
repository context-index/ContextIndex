// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Api.Documentation;
using ContextIndex.Core.Security;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// RFC 7807 problem responses of the HTTP API in every environment (docs/API.md, "Errors"): parameter binding failures,
/// malformed JSON bodies and unsupported media types become a <c>400</c>/<c>415</c> validation problem that names the offending
/// field; any other unhandled exception becomes a generic <c>500</c> (logged, never returned); body-less error statuses (401,
/// 403, 404, 405, ...) get a problem body. Exception details, stack traces, request headers and cookies are never part of an
/// API response — also not in Development, where the HTML developer exception page remains for UI pages only.
/// </summary>
public static partial class ApiProblems
{
    public const string InvalidRequestTitle = "Invalid request";
    /// <summary>Field name used for errors of the request body as a whole (missing body, invalid JSON syntax).</summary>
    public const string BodyField = "body";

    /// <summary>Requests answered with problem details by <see cref="HandleExceptionAsync"/> and <see cref="StatusProblemMiddleware"/>.</summary>
    public static bool IsApiPath(PathString path) => path.StartsWithSegments("/api");

    /// <summary>A 400 validation problem: <c>detail</c> is "field: message" for the first error, <c>errors</c> holds all of them.</summary>
    public static IResult Validation(IReadOnlyDictionary<string, string[]> errors, string? detail = null, int statusCode = StatusCodes.Status400BadRequest) =>
        Results.ValidationProblem(errors.ToDictionary(e => e.Key, e => e.Value), detail ?? FirstError(errors), statusCode: statusCode, title: InvalidRequestTitle);

    /// <summary>"field: message" of the first validation error (the <c>detail</c> of every validation problem), or null without errors.</summary>
    public static string? FirstError(IEnumerable<KeyValuePair<string, string[]>> errors) =>
        errors.FirstOrDefault(e => e.Value is { Length: > 0 }) is { Key: not null } first ? $"{first.Key}: {first.Value[0]}" : null;

    /// <summary>The <c>type</c> of a 429 problem (ASP.NET Core has no default for it): RFC 6585, section 4.</summary>
    public const string TooManyRequestsType = "https://tools.ietf.org/html/rfc6585#section-4";

    /// <summary>
    /// Completes every problem response of the server (registered as <c>ProblemDetailsOptions.CustomizeProblemDetails</c>): each has
    /// <c>type</c>, <c>title</c>, <c>status</c> and a human-readable <c>detail</c> (docs/API.md, "Errors"). ASP.NET Core fills
    /// <c>type</c> and <c>title</c> only for the statuses it knows (not 429) and never <c>detail</c>; validation problems get their first
    /// error, other problems a sentence for their status.
    /// </summary>
    public static void Complete(Microsoft.AspNetCore.Mvc.ProblemDetails problem, int responseStatus)
    {
        problem.Status ??= responseStatus >= 400 ? responseStatus : StatusCodes.Status500InternalServerError;
        var status = problem.Status.Value;
        problem.Type ??= status == StatusCodes.Status429TooManyRequests ? TooManyRequestsType : "about:blank";
        if (string.IsNullOrWhiteSpace(problem.Title))
            problem.Title = Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status) is { Length: > 0 } phrase ? phrase : "Error";
        if (string.IsNullOrWhiteSpace(problem.Detail))
            problem.Detail = (problem as HttpValidationProblemDetails)?.Errors is { Count: > 0 } errors ? FirstError(errors) : DefaultDetail(status, problem.Title);
    }

    private static string DefaultDetail(int status, string title) => status switch
    {
        StatusCodes.Status400BadRequest => "The request is invalid.",
        StatusCodes.Status409Conflict => "The request conflicts with the current state of the resource.",
        StatusCodes.Status413PayloadTooLarge => "The request body is too large.",
        StatusCodes.Status429TooManyRequests => "Too many requests. Wait before retrying.",
        StatusCodes.Status500InternalServerError => SafeErrors.GenericMessage,
        StatusCodes.Status503ServiceUnavailable => "The service is temporarily unavailable. Try again later.",
        _ => title.EndsWith('.') ? title : title + ".",
    };

    public static IResult Validation(string field, string message, int statusCode = StatusCodes.Status400BadRequest) =>
        Validation(new Dictionary<string, string[]> { [field] = [message] }, statusCode: statusCode);

    /// <summary>
    /// Exception handler of <c>/api</c> requests (registered with <c>UseExceptionHandler</c> for API paths in every environment).
    /// </summary>
    public static Task HandleExceptionAsync(HttpContext context)
    {
        var feature = context.Features.Get<IExceptionHandlerFeature>();
        var exception = feature?.Error;
        // The exception handler middleware clears the endpoint and route values before it calls the handler; restore them so
        // that the field names and the catalog entries of the failed endpoint are found.
        if (feature?.Endpoint is { } endpoint && context.GetEndpoint() is null) context.SetEndpoint(endpoint);
        if (feature?.RouteValues is { Count: > 0 } routeValues && context.Request.RouteValues.Count == 0)
            foreach (var (key, value) in routeValues) context.Request.RouteValues[key] = value;
        var result = exception is BadHttpRequestException bad
            ? FromBadRequest(context, bad)
            : Results.Problem(SafeErrors.GenericMessage, statusCode: StatusCodes.Status500InternalServerError, title: "Unexpected error");
        return result.ExecuteAsync(context);
    }

    /// <summary>Binding errors are client errors: they are answered, not logged as unhandled exceptions.</summary>
    public static bool IsClientError(Exception exception) => exception is BadHttpRequestException;

    /// <summary>Maps a parameter binding failure of a minimal API endpoint (or of Kestrel) to a problem response that names the field.</summary>
    public static IResult FromBadRequest(HttpContext context, BadHttpRequestException exception)
    {
        var message = exception.Message;
        var status = exception.StatusCode is >= 400 and < 500 ? exception.StatusCode : StatusCodes.Status400BadRequest;
        if (status == StatusCodes.Status413PayloadTooLarge)
            return Results.Problem("The request body is too large.", statusCode: status, title: "Payload too large");
        if (status == StatusCodes.Status415UnsupportedMediaType || UnsupportedMediaType().IsMatch(message))
            return Results.Problem("Send the request body as JSON with the header Content-Type: application/json.",
                statusCode: StatusCodes.Status415UnsupportedMediaType, title: "Unsupported media type");
        if (exception.InnerException is JsonException json) return FromJson(context, json, BodyParameterType(context, message));
        if (MissingBody().IsMatch(message) || (RequiredParameter().Match(message) is { Success: true } body && body.Groups["source"].Value.Contains("body", StringComparison.OrdinalIgnoreCase)))
            return Validation(BodyField, "A JSON request body is required.");
        var route = ApiParameterCatalog.RouteOf(context.GetEndpoint());
        if (RequiredParameter().Match(message) is { Success: true } required)
        {
            var name = RequestKey(context, required.Groups["name"].Value);
            return Validation(name, ApiParameterCatalog.Find(route, name)?.RequiredMessage ?? "This parameter is required.");
        }
        if (BindFailure().Match(message) is { Success: true } bind)
        {
            var name = RequestKey(context, bind.Groups["name"].Value);
            var value = bind.Groups["value"].Value;
            if (value.Length > 80) value = value[..80] + "…";
            var expected = ApiParameterCatalog.Find(route, name) is { Values.Count: > 0, Closed: true } doc
                ? "one of: " + string.Join(", ", doc.Values.Select(v => v.Value))
                : DescribeTypeName(bind.Groups["type"].Value);
            return Validation(name, $"'{value}' is not valid here: expected {expected}.");
        }
        return Results.Problem("The request is invalid.", statusCode: status, title: InvalidRequestTitle);
    }

    /// <summary>A JSON body that cannot be read: syntax errors point at the line and position, type errors at the field.</summary>
    /// <summary>The CLR type of the endpoint's JSON body (accepts metadata, else the handler parameter the binding message names).</summary>
    private static Type? BodyParameterType(HttpContext context, string message)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint is null) return null;
        var accepted = endpoint.Metadata.GetOrderedMetadata<IAcceptsMetadata>().Select(m => m.RequestType).LastOrDefault(t => t is not null);
        if (accepted is not null) return accepted;
        var name = ReadFailure().Match(message) is { Success: true } read ? read.Groups["name"].Value : null;
        return endpoint.Metadata.GetMetadata<MethodInfo>()?.GetParameters().FirstOrDefault(p => p.Name == name)?.ParameterType;
    }

    private static IResult FromJson(HttpContext context, JsonException json, Type? bodyType)
    {
        if (MissingRequiredProperties().Match(json.Message) is { Success: true } missing)
        {
            var errors = missing.Groups["names"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(n => n.Trim('\'')).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)
                .ToDictionary(n => n, _ => new[] { "This property is required." }, StringComparer.Ordinal);
            if (errors.Count > 0) return Validation(errors);
        }
        var path = json.Path is { Length: > 1 } p && p.StartsWith("$.", StringComparison.Ordinal) ? p[2..] : json.Path is { Length: > 1 } q && q.StartsWith('$') ? q[1..] : null;
        var position = json.LineNumber is { } line ? $" (line {line + 1}, position {(json.BytePositionInLine ?? 0) + 1})" : "";
        if (ConversionFailure().IsMatch(json.Message) && path is not null)
        {
            var target = bodyType is null ? null : ResolvePath(bodyType, path);
            return Validation(path, (target is null ? "The value has the wrong type" : "Expected " + DescribeType(target)) + position + ".");
        }
        return Validation(BodyField, "The request body is not valid JSON" + position + ".");
    }

    /// <summary>The query or route key the client sent for a bound name (binding messages use the C# parameter or property name).</summary>
    private static string RequestKey(HttpContext context, string name)
    {
        foreach (var key in context.Request.Query.Keys)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) return key;
        foreach (var key in context.Request.RouteValues.Keys)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) return key;
        return name.Length > 0 ? char.ToLowerInvariant(name[0]) + name[1..] : name;
    }

    /// <summary>
    /// An <see cref="ArgumentException"/> of a service: a validation problem for the request parameter it names ("groupBy must be
    /// one of ...", "'from' must be before 'to'", <see cref="ArgumentException.ParamName"/>), otherwise a plain 400 problem.
    /// </summary>
    public static IResult FromArgumentException(HttpContext context, ArgumentException exception)
    {
        var message = exception.Message;
        if (exception.ParamName is { } paramName)
        {
            var suffix = $" (Parameter '{paramName}')";
            if (message.EndsWith(suffix, StringComparison.Ordinal)) message = message[..^suffix.Length];
        }
        var field = FieldOf(context, exception.ParamName) ?? (LeadingWord().Match(message) is { Success: true } word ? FieldOf(context, word.Groups["word"].Value) : null);
        return field is null
            ? Results.Problem(message, statusCode: StatusCodes.Status400BadRequest, title: InvalidRequestTitle)
            : Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] }, message, statusCode: StatusCodes.Status400BadRequest, title: InvalidRequestTitle);
    }

    private static string? FieldOf(HttpContext context, string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (var key in context.Request.Query.Keys)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) return key;
        foreach (var key in context.Request.RouteValues.Keys)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) return key;
        return null;
    }

    /// <summary>Problem body of an error status that an endpoint, authentication or routing left without a body.</summary>
    public static IResult ForStatus(HttpContext context, int status) => status switch
    {
        StatusCodes.Status401Unauthorized => Results.Problem(
            "Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.",
            statusCode: status, title: "Unauthorized"),
        StatusCodes.Status403Forbidden => Results.Problem(
            "You are authenticated but not allowed to do this: the endpoint needs another role or project permission, an API key with the write or admin scope (beyond knowledge reads), or a browser session.",
            statusCode: status, title: "Forbidden"),
        StatusCodes.Status404NotFound when context.GetEndpoint() is null => Results.Problem(
            $"No API endpoint matches {context.Request.Method} {context.Request.Path}. See /api/docs for the available endpoints.", statusCode: status, title: "Not found"),
        StatusCodes.Status404NotFound => Results.Problem("The resource does not exist or is not accessible.", statusCode: status, title: "Not found"),
        StatusCodes.Status405MethodNotAllowed => Results.Problem(
            $"{context.Request.Method} is not supported by {context.Request.Path}." + (context.Response.Headers.Allow is { Count: > 0 } allow ? $" Allowed: {allow}." : ""),
            statusCode: status, title: "Method not allowed"),
        StatusCodes.Status415UnsupportedMediaType => Results.Problem("Send the request body as JSON with the header Content-Type: application/json.",
            statusCode: status, title: "Unsupported media type"),
        _ => Results.Problem(DefaultDetail(status, Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status) is { Length: > 0 } phrase ? phrase : "Error"),
            statusCode: status),
    };

    private static Type? ResolvePath(Type type, string path)
    {
        var current = type;
        foreach (Match segment in PathSegment().Matches(path))
        {
            current = Nullable.GetUnderlyingType(current) ?? current;
            if (segment.Groups["index"].Success)
            {
                current = ElementType(current);
                if (current is null) return null;
                continue;
            }
            var name = segment.Groups["name"].Value;
            if (current.IsGenericType && current.GetGenericTypeDefinition() is var definition
                && (definition == typeof(Dictionary<,>) || definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>)))
            {
                current = current.GetGenericArguments()[1];
                continue;
            }
            var property = current.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (property is null) return null;
            current = property.PropertyType;
        }
        return current;
    }

    private static Type? ElementType(Type type)
    {
        if (type.IsArray) return type.GetElementType();
        if (type == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(type)) return null;
        return type.GetInterfaces().Append(type).FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
    }

    /// <summary>What a JSON value of this type looks like, for error messages.</summary>
    public static string DescribeType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum) return "one of: " + string.Join(", ", Enum.GetNames(type));
        if (type == typeof(bool)) return "true or false";
        if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) || type == typeof(uint) || type == typeof(ulong))
            return "a whole number";
        if (type == typeof(double) || type == typeof(float) || type == typeof(decimal)) return "a number";
        if (type == typeof(string)) return "a text value (JSON string)";
        if (type == typeof(Guid)) return "a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90";
        if (type == typeof(DateTimeOffset) || type == typeof(DateTime)) return "a date and time such as 2026-11-22T08:30:00Z";
        if (ElementType(type) is not null) return "a list (JSON array)";
        return "an object";
    }

    /// <summary>The type of a binding message ("int? page", "Guid id") in words.</summary>
    private static string DescribeTypeName(string typeName) => SimpleTypeName(typeName) switch
    {
        "int" or "long" or "short" or "Int32" or "Int64" or "Int16" or "uint" or "ulong" => "a whole number",
        "double" or "float" or "decimal" or "Double" or "Single" or "Decimal" => "a number",
        "bool" or "Boolean" => "true or false",
        "Guid" => "a GUID such as 3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90",
        "DateTimeOffset" or "DateTime" => "a date and time such as 2026-11-22T08:30:00Z",
        var other when other.EndsWith("[]", StringComparison.Ordinal) => DescribeTypeName(other[..^2]),
        _ => "a value of the documented type",
    };

    /// <summary>"Nullable&lt;int&gt;", "System.Int32?", "int?" → "int"/"Int32".</summary>
    private static string SimpleTypeName(string typeName)
    {
        var name = typeName.Trim();
        if (name.StartsWith("Nullable<", StringComparison.Ordinal) && name.EndsWith('>')) name = name["Nullable<".Length..^1];
        name = name.TrimEnd('?');
        var dot = name.LastIndexOf('.');
        return dot >= 0 && !name.EndsWith("[]", StringComparison.Ordinal) ? name[(dot + 1)..] : name;
    }

    public static string Invariant(long value) => value.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex("""^Required parameter "(?:(?<type>[^"]*) )?(?<name>[^" ]+)" was not provided from (?<source>[^.]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex RequiredParameter();

    [GeneratedRegex("""^Failed to bind parameter "(?:(?<type>[^"]*) )?(?<name>[^" ]+)" from "(?<value>.*)"\.?$""", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex BindFailure();

    [GeneratedRegex("""^Failed to read parameter "(?:(?<type>[^"]*) )?(?<name>[^" ]+)" from the request body""", RegexOptions.CultureInvariant)]
    private static partial Regex ReadFailure();

    [GeneratedRegex("""^Implicit body inferred for parameter|^Required parameter "[^"]*" was not provided from body""", RegexOptions.CultureInvariant)]
    private static partial Regex MissingBody();

    [GeneratedRegex("""^Expected a supported (JSON|form) media type""", RegexOptions.CultureInvariant)]
    private static partial Regex UnsupportedMediaType();

    [GeneratedRegex("""^The JSON value could not be converted""", RegexOptions.CultureInvariant)]
    private static partial Regex ConversionFailure();

    [GeneratedRegex("""missing required properties including: (?<names>.+?)\.?$""", RegexOptions.CultureInvariant)]
    private static partial Regex MissingRequiredProperties();

    [GeneratedRegex("""(?<name>[^.\[\]]+)|\[(?<index>\d+)\]""", RegexOptions.CultureInvariant)]
    private static partial Regex PathSegment();

    [GeneratedRegex("""^'?(?<word>[A-Za-z][A-Za-z0-9]*)'?\s""", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingWord();
}

/// <summary>
/// Gives body-less error responses of <c>/api</c> requests (authentication challenges, forbidden, unknown routes, method
/// mismatches, endpoints returning a bare status code) an RFC 7807 body.
/// </summary>
public sealed class StatusProblemMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        // Every 401 carries a challenge (RFC 9110), whichever component produced it.
        context.Response.OnStarting(static state =>
        {
            var response = ((HttpContext)state).Response;
            if (response.StatusCode == StatusCodes.Status401Unauthorized && response.Headers.WWWAuthenticate.Count == 0)
                response.Headers.WWWAuthenticate = Modules.Identity.ApiKeyAuthentication.MissingCredentialsChallenge;
            return Task.CompletedTask;
        }, context);
        await next(context);
        var response = context.Response;
        if (response.HasStarted || response.StatusCode < 400 || response.ContentLength is not null || !string.IsNullOrEmpty(response.ContentType)
            || HttpMethods.IsHead(context.Request.Method))
            return;
        await ApiProblems.ForStatus(context, response.StatusCode).ExecuteAsync(context);
    }
}
