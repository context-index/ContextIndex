// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace ContextIndex.Analyzers.Html;

/// <summary>DOM helpers shared by the HTML analyzer components.</summary>
internal static partial class HtmlDom
{
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();

    public static bool IsHtml(IElement element) => element.NamespaceUri == NamespaceNames.HtmlUri;

    public static bool IsSvg(IElement element) => element.NamespaceUri == NamespaceNames.SvgUri;

    public static bool IsHeading(IElement element) =>
        IsHtml(element) && element.LocalName.Length == 2 && element.LocalName[0] == 'h' && element.LocalName[1] is >= '1' and <= '6';

    public static int HeadingLevel(IElement element) => element.LocalName[1] - '0';

    public static bool HasClass(IElement element, string token)
    {
        var classes = element.GetAttribute("class");
        if (string.IsNullOrEmpty(classes)) return false;
        foreach (var part in classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(part, token, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static bool ClassContains(IElement element, string fragment)
    {
        var classes = element.GetAttribute("class");
        return !string.IsNullOrEmpty(classes) && classes.Contains(fragment, StringComparison.OrdinalIgnoreCase);
    }

    public static string? Attribute(IElement element, string name)
    {
        var value = element.GetAttribute(name);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public static string Collapse(string? text) => string.IsNullOrEmpty(text) ? "" : Whitespace().Replace(text, " ").Trim();

    public static string Truncate(string text, int max)
    {
        if (text.Length <= max) return text;
        var cut = text.LastIndexOf(' ', max);
        return (cut > max / 2 ? text[..cut] : text[..max]) + "…";
    }

    /// <summary>Text of an element with line breaks for <c>&lt;br&gt;</c> and block children, skipping scripts and styles.</summary>
    public static string TextWithBreaks(IElement element)
    {
        var sb = new StringBuilder();
        Append(element, sb);
        return sb.ToString();

        static void Append(INode node, StringBuilder sb)
        {
            foreach (var child in node.ChildNodes)
            {
                switch (child)
                {
                    case IText text:
                        sb.Append(text.Data);
                        break;
                    case IElement el when el.LocalName is "script" or "style" or "template":
                        break;
                    case IElement el when el.LocalName is "br":
                        sb.Append('\n');
                        break;
                    case IElement el when el.LocalName is "p" or "li" or "div" or "tr":
                        sb.Append('\n');
                        Append(el, sb);
                        sb.Append('\n');
                        break;
                    case IElement el:
                        Append(el, sb);
                        break;
                }
            }
        }
    }

    /// <summary>Collapsed text of an element excluding descendants matched by <paramref name="skip"/>.</summary>
    public static string OwnText(IElement element, Func<IElement, bool> skip)
    {
        var sb = new StringBuilder();
        Append(element, sb, skip);
        return Collapse(sb.ToString());

        static void Append(INode node, StringBuilder sb, Func<IElement, bool> skip)
        {
            foreach (var child in node.ChildNodes)
            {
                if (child is IText text) sb.Append(text.Data);
                else if (child is IElement el && !skip(el) && el.LocalName is not ("script" or "style" or "template" or "title" or "desc"))
                {
                    sb.Append(' ');
                    Append(el, sb, skip);
                    sb.Append(' ');
                }
            }
        }
    }

    /// <summary>Descendant elements of <paramref name="root"/> in document order, iteratively (no recursion).</summary>
    public static IEnumerable<IElement> Descendants(IElement root)
    {
        var stack = new Stack<IElement>();
        for (var i = root.Children.Length - 1; i >= 0; i--) stack.Push(root.Children[i]);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            yield return current;
            for (var i = current.Children.Length - 1; i >= 0; i--) stack.Push(current.Children[i]);
        }
    }

    public static bool HasAncestor(IElement element, Func<IElement, bool> predicate)
    {
        for (var p = element.ParentElement; p is not null; p = p.ParentElement)
        {
            if (predicate(p)) return true;
        }
        return false;
    }
}
