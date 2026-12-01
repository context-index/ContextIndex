// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ContextIndex.IntegrationTests.Hosting;

/// <summary>
/// Lets a disposed <see cref="WebApplicationFactory{TEntryPoint}"/> drop its test server, host, clients and builder delegates.
/// </summary>
/// <remarks>
/// The factory keeps them after disposal, and the factory itself stays reachable for as long as its test class is: through the test
/// framework's context, which every timer, thread or loop started during the test captured with the execution context. One such capture
/// that outlives the test (in the product, a library or the framework) then keeps the whole stopped host; with this only the empty factory
/// stays. The product's own captures are fixed where they are (<see cref="HostLeakTests"/> checks that disposed hosts are collected);
/// this keeps a capture that was missed from costing a host's memory per test.
/// </remarks>
internal static class FactoryRelease
{
    public static void Release<TEntryPoint>(WebApplicationFactory<TEntryPoint> factory) where TEntryPoint : class
    {
        for (var type = factory.GetType(); type is not null; type = type.BaseType)
        {
            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(WebApplicationFactory<>)) continue;
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType.IsValueType || field.FieldType == typeof(string)) continue;
                try
                {
                    switch (field.GetValue(factory))
                    {
                        case null:
                            break;
                        case IList { IsReadOnly: false, IsFixedSize: false } list:
                            list.Clear();
                            break;
                        default:
                            field.SetValue(factory, null);
                            break;
                    }
                }
                catch (Exception ex) when (ex is FieldAccessException or ArgumentException or NotSupportedException)
                {
                }
            }
            return;
        }
    }
}
