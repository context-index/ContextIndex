// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;

namespace ContextIndex.Api.Documentation;

/// <summary>
/// Validates the query and route parameters of an endpoint against <see cref="ApiParameterCatalog"/> before it runs: required
/// text parameters must not be blank, closed value sets (mode, direction, minimumCertainty, ...) are enforced case-insensitively,
/// numbers must not be below their minimum and texts not longer than their maximum. Violations are a 400 validation problem
/// naming every offending field ("q: The search text is required."). Values that cannot be bound at all (page=abc) never reach
/// the endpoint; <see cref="ApiProblems.FromBadRequest"/> answers those.
/// </summary>
public static class ApiParameterValidation
{
    private sealed record BoundParameter(string Name, Type Type, bool RequiredText);

    /// <summary>Endpoint filter factory (added to every API group by <see cref="ApiEndpoints.WithProblemResponses"/>).</summary>
    public static EndpointFilterDelegate Create(EndpointFilterFactoryContext context, EndpointFilterDelegate next)
    {
        var parameters = Describe(context.MethodInfo);
        if (parameters.Count == 0) return next;
        string? route = null;
        return async invocation =>
        {
            var http = invocation.HttpContext;
            route ??= ApiParameterCatalog.RouteOf(http.GetEndpoint());
            var errors = Validate(http, route, parameters);
            return errors is null ? await next(invocation) : ApiProblems.Validation(errors);
        };
    }

    private static Dictionary<string, string[]>? Validate(HttpContext http, string route, IReadOnlyList<BoundParameter> parameters)
    {
        Dictionary<string, string[]>? errors = null;
        foreach (var parameter in parameters)
        {
            var location = http.Request.RouteValues.ContainsKey(parameter.Name) ? "path" : "query";
            var doc = ApiParameterCatalog.Find(route, parameter.Name, location);
            var values = Raw(http, parameter.Name);
            var message = Check(parameter, doc, values);
            if (message is null) continue;
            errors ??= new Dictionary<string, string[]>(StringComparer.Ordinal);
            errors[parameter.Name] = [message];
        }
        return errors;
    }

    private static string? Check(BoundParameter parameter, ApiParameterDoc? doc, StringValues values)
    {
        if (parameter.RequiredText && values.All(string.IsNullOrWhiteSpace))
            return doc?.RequiredMessage ?? "This parameter is required.";
        if (doc is null || values.Count == 0) return null;
        foreach (var raw in values)
        {
            if (raw is null) continue;
            var value = raw.Trim();
            if (value.Length == 0) continue;
            if (doc.MaxLength is { } maxLength && raw.Length > maxLength)
                return $"At most {maxLength} characters are allowed.";
            if (doc.Closed && doc.Values.Count > 0 && !doc.Values.Any(v => string.Equals(v.Value, value, StringComparison.OrdinalIgnoreCase))
                && !doc.Aliases.Contains(value, StringComparer.OrdinalIgnoreCase))
                return $"'{Clip(value)}' is not allowed. Allowed values: {string.Join(", ", doc.Values.Select(v => v.Value))}.";
            if (doc.Minimum is { } minimum && IsNumber(parameter.Type)
                && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number < minimum)
                return $"Must be at least {ApiProblems.Invariant(minimum)}.";
        }
        return null;
    }

    private static string Clip(string value) => value.Length > 60 ? value[..60] + "…" : value;

    private static StringValues Raw(HttpContext http, string name)
    {
        if (http.Request.RouteValues.TryGetValue(name, out var routeValue) && routeValue is not null)
            return new StringValues(Convert.ToString(routeValue, CultureInfo.InvariantCulture));
        return http.Request.Query.TryGetValue(name, out var query) ? query : StringValues.Empty;
    }

    private static bool IsNumber(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(double) || type == typeof(float) || type == typeof(decimal);
    }

    private static List<BoundParameter> Describe(MethodInfo method)
    {
        var nullability = new NullabilityInfoContext();
        var list = new List<BoundParameter>();
        foreach (var parameter in method.GetParameters())
        {
            if (parameter.GetCustomAttribute<AsParametersAttribute>() is not null)
            {
                foreach (var property in parameter.ParameterType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    var name = property.GetCustomAttribute<FromQueryAttribute>()?.Name ?? property.GetCustomAttribute<FromRouteAttribute>()?.Name;
                    if (name is null || !IsSimple(property.PropertyType)) continue;
                    list.Add(new BoundParameter(name, property.PropertyType, IsRequiredText(property.PropertyType, nullability.Create(property).ReadState)));
                }
                continue;
            }
            if (parameter.GetCustomAttribute<FromBodyAttribute>() is not null || parameter.GetCustomAttribute<FromServicesAttribute>() is not null
                || parameter.GetCustomAttribute<FromHeaderAttribute>() is not null || parameter.GetCustomAttribute<FromFormAttribute>() is not null
                || !IsSimple(parameter.ParameterType))
                continue;
            var parameterName = parameter.GetCustomAttribute<FromQueryAttribute>()?.Name ?? parameter.GetCustomAttribute<FromRouteAttribute>()?.Name ?? parameter.Name;
            if (parameterName is null) continue;
            list.Add(new BoundParameter(parameterName, parameter.ParameterType,
                IsRequiredText(parameter.ParameterType, nullability.Create(parameter).ReadState) && !parameter.HasDefaultValue));
        }
        return list;
    }

    private static bool IsRequiredText(Type type, NullabilityState state) => type == typeof(string) && state == NullabilityState.NotNull;

    private static bool IsSimple(Type type)
    {
        if (type.IsArray) type = type.GetElementType()!;
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(Guid) || type == typeof(DateTimeOffset)
               || type == typeof(DateTime) || type == typeof(DateOnly) || type == typeof(TimeSpan);
    }
}
