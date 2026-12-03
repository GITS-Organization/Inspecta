using Inspecta.Application.Certificates;

namespace Inspecta.Domain.Tests;

/// <summary>What a box of the certificate shows when the form of a machine changed, and which "Test Type" boxes are ticked.</summary>
public sealed class CertificateFormValueTests
{
    private static TemplateField Field(string template, string key) =>
        CertificateTemplateCatalog.Find(template)!.Fields.Single(field => field.Key == key);

    private static string? Value(string template, string key, Dictionary<string, string>? saved = null, string? prefill = null, string? description = null) =>
        FieldValues.Of(Field(template, key), saved ?? [], prefill, description);

    [Fact]
    public void ValuesSavedUnderTheKeysOfTheOldFormFillTheNewBoxes()
    {
        var saved = new Dictionary<string, string>
        {
            ["allowableDeflection"] = "L/750", ["actualDeflection"] = "12 mm", ["staticLoadTestDynamicLoadTest"] = "12.5 / 11 ton"
        };

        Assert.Equal("L/750 / 12 mm", Value("girder_crane", "allowableActualDeflection", saved));
        Assert.Equal("12.5 / 11 ton", Value("girder_crane", "staticLoadTest", saved));
        Assert.Null(Value("girder_crane", "dynamicLoadTest", saved));
        Assert.Equal("12 mm", Value("girder_crane", "allowableActualDeflection", new() { ["actualDeflection"] = "12 mm", ["allowableDeflection"] = " " }));
    }

    [Fact]
    public void WhatTheInspectorSavedWinsEvenWhenItIsEmpty()
    {
        Assert.Equal("", Value("girder_crane", "staticLoadTest", new() { ["staticLoadTest"] = "", ["staticLoadTestDynamicLoadTest"] = "9" }));
        Assert.Equal("Done", Value("elevator", "lockingDevices", new() { ["lockingDevices"] = "Done" }));
    }

    [Fact]
    public void AnUntouchedBoxShowsTheMachinesDetailThenTheTextOfTheForm()
    {
        Assert.Equal("Toyota", Value("forklift", "manufacturer", prefill: "Toyota"));
        Assert.Equal("Function Test Accept", Value("elevator", "lockingDevices"));
        Assert.Equal("Chain Sling Grade 4", Value("gear", "description", description: "Chain Sling Grade 4"));
        Assert.Null(Value("gear", "swl", description: "Chain Sling Grade 4"));
    }

    [Fact]
    public void TheTickedTestTypesAreReadInTheOrderOfTheForm()
    {
        Assert.Equal("loadTest,ndt", TestTypes.Join(["ndt", "loadTest", "ndt"]));
        Assert.Equal("", TestTypes.Join([]));
        Assert.Throws<ArgumentException>(() => TestTypes.Join(["x-ray"]));
    }

    [Theory]
    [InlineData(null, null, "", null)]
    [InlineData(null, "Proof load", "other", "Proof load")]
    [InlineData(null, "Visual & function test", "visualFunction", null)]
    [InlineData(null, "Visual and Function Examination", "visualFunction", null)]
    [InlineData(null, "load test", "loadTest", null)]
    [InlineData("", "Proof load", "", null)]
    [InlineData("loadTest,other", "Proof load", "loadTest,other", "Proof load")]
    [InlineData("visualFunction", "Proof load", "visualFunction", null)]
    public void ACertificateWithoutTickedBoxesTicksThemFromItsFreeText(string? ticked, string? text, string expected, string? other)
    {
        var selection = TestTypes.Selected(ticked, text);

        Assert.Equal(expected, string.Join(",", selection.Types));
        Assert.Equal(other, selection.Other);
    }
}
