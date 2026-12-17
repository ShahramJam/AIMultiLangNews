using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MultiLangNews.Common.Models;
using Xunit;

namespace MultiLangNews.Tests.Architecture;

public sealed class SliceArchitectureTests
{
    private const string FeaturesPrefix = "MultiLangNews.Features.";

    // Explicit allowed UI composition dependencies between slices
    private static readonly HashSet<(string SourceSlice, string TargetSlice)> AllowedSliceDependencies =
    [
        ("FrontPage", "CategoryPagination"),
        ("ArticleDetail", "RelatedArticles"),
        ("ArticleDetail", "ReadingEnhancements"),
        ("HealthDashboard", "AiIngestion") // Status page triggers manual sync on GeminiNewsWorker
    ];

    [Fact]
    public void FeatureSlices_ShouldNotHaveUnauthorizedCrossSliceDependencies()
    {
        var assembly = typeof(NewsArticle).Assembly;
        var featureTypes = assembly.GetTypes()
            .Where(t => t.Namespace is not null && t.Namespace.StartsWith(FeaturesPrefix, StringComparison.Ordinal))
            .Where(t => !t.Name.StartsWith('<')) // Ignore compiler-generated state machines/lambdas
            .ToList();

        Assert.NotEmpty(featureTypes);

        var violations = new List<string>();

        foreach (var type in featureTypes)
        {
            var sourceSlice = GetSliceName(type.Namespace!);
            if (sourceSlice is null) continue;

            foreach (var referencedType in GetReferencedTypes(type))
            {
                if (referencedType.Namespace is null ||
                    !referencedType.Namespace.StartsWith(FeaturesPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var targetSlice = GetSliceName(referencedType.Namespace);
                if (targetSlice is null || string.Equals(sourceSlice, targetSlice, StringComparison.Ordinal))
                    continue;

                if (!AllowedSliceDependencies.Contains((sourceSlice, targetSlice)))
                {
                    violations.Add($"{type.FullName} ({sourceSlice}) -> {referencedType.FullName} ({targetSlice})");
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void CommonNamespace_ShouldNeverDependOnFeatureSlices()
    {
        var assembly = typeof(NewsArticle).Assembly;
        var commonTypes = assembly.GetTypes()
            .Where(t => t.Namespace is not null && t.Namespace.StartsWith("MultiLangNews.Common", StringComparison.Ordinal))
            .Where(t => !t.Name.StartsWith('<'))
            .ToList();

        var violations = new List<string>();

        foreach (var type in commonTypes)
        {
            foreach (var referencedType in GetReferencedTypes(type))
            {
                if (referencedType.Namespace is not null &&
                    referencedType.Namespace.StartsWith(FeaturesPrefix, StringComparison.Ordinal))
                {
                    violations.Add($"{type.FullName} -> {referencedType.FullName}");
                }
            }
        }

        Assert.Empty(violations);
    }

    private static string? GetSliceName(string ns)
    {
        var remainder = ns[FeaturesPrefix.Length..];
        var dotIndex = remainder.IndexOf('.');
        return dotIndex < 0 ? remainder : remainder[..dotIndex];
    }

    private static IEnumerable<Type> GetReferencedTypes(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        if (type.BaseType is not null)
            yield return type.BaseType;

        foreach (var iface in type.GetInterfaces())
            yield return iface;

        foreach (var field in type.GetFields(flags))
            yield return field.FieldType;

        foreach (var prop in type.GetProperties(flags))
            yield return prop.PropertyType;

        foreach (var ctor in type.GetConstructors(flags))
        {
            foreach (var param in ctor.GetParameters())
                yield return param.ParameterType;
        }

        foreach (var method in type.GetMethods(flags))
        {
            yield return method.ReturnType;
            foreach (var param in method.GetParameters())
                yield return param.ParameterType;
        }
    }
}
