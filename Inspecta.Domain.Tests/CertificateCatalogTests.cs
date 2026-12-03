using Inspecta.Application.Certificates;

namespace Inspecta.Domain.Tests;

/// <summary>The certificate templates and the machine-to-template mapping taken from Integrity's forms of 2026-12.</summary>
public sealed class CertificateCatalogTests
{
    [Fact]
    public void ThereAreTwentySixTemplatesAndSixtyThreeKnownMachines()
    {
        Assert.Equal(26, CertificateTemplateCatalog.Templates.Count);
        Assert.Equal(63, CertificateTemplateCatalog.Items.Count);
        Assert.Empty(CertificateTemplateCatalog.Basic.Checklist);
    }

    [Theory]
    [InlineData("conveyor_belt", 4)]
    [InlineData("diesel_generator", 2)]
    [InlineData("elevator", 5)]
    [InlineData("forklift", 6)]
    [InlineData("reach_stacker", 6)]
    [InlineData("manlift", 9)]
    [InlineData("girder_crane", 5)]
    [InlineData("hoist_crane", 4)]
    [InlineData("rtg", 6)]
    [InlineData("sts", 6)]
    [InlineData("side_boom_crane", 8)]
    [InlineData("telescopic_crane", 11)]
    [InlineData("lattice_boom_crane", 8)]
    [InlineData("tower_crane", 8)]
    [InlineData("wheel_excavator", 7)]
    [InlineData("crawler_excavator", 6)]
    [InlineData("wheel_loader_bucket", 6)]
    [InlineData("wheel_loader_fork", 5)]
    [InlineData("dump_truck", 4)]
    [InlineData("trailer_truck", 4)]
    [InlineData("basic", 0)]
    [InlineData("gear", 0)]
    [InlineData("working_rate", 0)]
    [InlineData("vibrator_compactor", 0)]
    [InlineData("grader", 0)]
    [InlineData("concrete_mixer", 0)]
    public void EveryTemplateHasTheSectionsOfItsForm(string key, int sections) =>
        Assert.Equal(sections, CertificateTemplateCatalog.Find(key)!.Checklist.Count);

    [Theory]
    [InlineData("sts", 74)]
    [InlineData("rtg", 73)]
    [InlineData("girder_crane", 70)]
    [InlineData("hoist_crane", 53)]
    [InlineData("elevator", 43)]
    [InlineData("wheel_loader_fork", 29)]
    [InlineData("forklift", 35)]
    [InlineData("reach_stacker", 26)]
    [InlineData("manlift", 29)]
    [InlineData("crawler_excavator", 26)]
    [InlineData("dump_truck", 15)]
    [InlineData("trailer_truck", 16)]
    [InlineData("wheel_loader_bucket", 34)]
    public void TheChecklistsHaveTheRowsOfTheForms(string key, int rows) =>
        Assert.Equal(rows, CertificateTemplateCatalog.Find(key)!.ChecklistPaths.Count());

    [Fact]
    public void RowKeysSavedBeforeTheNewFormsStillExist()
    {
        var manlift = CertificateTemplateCatalog.Find("manlift")!.ChecklistPaths.ToArray();
        Assert.Contains("superstructure.man_lift_control_valves", manlift);
        Assert.Contains("tires_and_wheels.sidewalls_cracks", manlift);
        var girder = CertificateTemplateCatalog.Find("girder_crane")!.ChecklistPaths;
        Assert.Contains(girder, path => path.EndsWith(".collector_post", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Forklift Truck", "forklift")]
    [InlineData("  forklift   TRUCK ", "forklift")]
    [InlineData("VNA forklift Lifter", "forklift")]
    [InlineData("Reach Stacker", "reach_stacker")]
    [InlineData("Gantry Crane", "girder_crane")]
    [InlineData("Over head crane", "girder_crane")]
    [InlineData("Jib Crane", "hoist_crane")]
    [InlineData("Electric Hoist (Monorail)", "hoist_crane")]
    [InlineData("Tower Crane", "tower_crane")]
    [InlineData("Telescopic Mobile Crane", "telescopic_crane")]
    [InlineData("Manlift", "manlift")]
    [InlineData("Scissor Lift", "manlift")]
    [InlineData("Chain Block", "gear")]
    [InlineData("Man Basket", "gear")]
    [InlineData("Lever Hoist", "gear")]
    [InlineData("Dee Shackle Screw Pin", "gear")]
    [InlineData("Conveyor Belt System", "conveyor_belt")]
    [InlineData("Diesel Generator", "diesel_generator")]
    [InlineData("Elevator", "elevator")]
    [InlineData("RTG", "rtg")]
    [InlineData("STS", "sts")]
    [InlineData("Piling Drilling machine", "working_rate")]
    [InlineData("Terminal Tractor", "working_rate")]
    [InlineData("Vibratory Compactor", "vibrator_compactor")]
    [InlineData("Grader", "grader")]
    [InlineData("Vehicle", "concrete_mixer")]
    [InlineData("Concrete Mixer Truck", "concrete_mixer")]
    [InlineData("Dump Truck", "dump_truck")]
    [InlineData("Trailer Truck", "trailer_truck")]
    [InlineData("Crawler Excavator", "crawler_excavator")]
    [InlineData("Backhoe Loader", "wheel_loader_bucket")]
    [InlineData("Wheel Loader With Fork Arm", "wheel_loader_fork")]
    [InlineData("Air Compressor", "basic")]
    [InlineData("Some unknown machine", "basic")]
    public void ANameIsMappedToItsTemplate(string name, string expected) =>
        Assert.Equal(expected, CertificateTemplateCatalog.Resolve(name).Template.Key);

    [Fact]
    public void EveryKnownNameResolvesToItsOwnTemplate()
    {
        foreach (var item in CertificateTemplateCatalog.Items)
        {
            foreach (var name in item.Aliases.Prepend(item.Name))
            {
                var match = CertificateTemplateCatalog.Resolve(name);
                Assert.Equal(item.Template, match.Template.Key);
                Assert.Equal(item, match.Item);
            }
        }
    }

    [Fact]
    public void TheFirstKnownNameWinsAndBlankNamesAreSkipped()
    {
        var match = CertificateTemplateCatalog.Resolve(null, " ", "Unknown thing", "Tower Crane", "Manlift");

        Assert.Equal("tower_crane", match.Template.Key);
        Assert.Equal("Tower Crane", match.Item!.Name);
        Assert.Null(CertificateTemplateCatalog.Resolve("Unknown thing").Item);
    }

    [Fact]
    public void TheStandardsAreThoseOfTheForms()
    {
        string[] Standards(string name) => CertificateTemplateCatalog.Resolve(name).Item!.Standards.ToArray();

        Assert.Equal(["BS EN ISO 3691-1:2015+A1:2020", "BS ISO 5057:2022"], Standards("Forklift Truck"));
        Assert.Equal(["BS 7121-2-5:2012"], Standards("Tower Crane"));
        Assert.Equal(["ISO 3691-1:2011"], Standards("Terminal tractor"));
        Assert.Equal(["EN 12642:2016"], Standards("Trailer Truck"));
        Assert.Equal(["BS 7121-2-9:2013"], Standards("STS"));
        Assert.Equal(["BS EN 280-1:2022", "BS ISO 18893:2024"], Standards("Scissor Lift"));
        Assert.Equal(["BS EN 474-1:2022", "BS EN 474-13:2022"], Standards("Vibrator Compactor"));
        Assert.Empty(Standards("Container"));
        Assert.Equal(["BS EN 13157:2004 +A1:2009"], Standards("Snatch Block"));
    }

    [Fact]
    public void TheHookIsSplitByGradeAndTheOldNameIsGradeFour()
    {
        var old = CertificateTemplateCatalog.Resolve("Hook With Safety Latch").Item!;
        var eight = CertificateTemplateCatalog.Resolve("Hook With Safety Latch grade 8").Item!;

        Assert.Equal("Hook With Safety Latch grade 4", old.Name);
        Assert.Equal("Hook With Safety Latch", old.PrintedName);
        Assert.True(old.Gear);
        Assert.Equal(["BS EN 1677-2:2001 +A1:2008"], eight.Standards);
        Assert.Equal("Hook With Safety Latch; Grade: 8", eight.Description);
    }

    [Fact]
    public void EveryMachineOfTheGearFormsUsesTheGearTemplate()
    {
        var gear = CertificateTemplateCatalog.Items.Where(item => item.Template == "gear").ToArray();

        Assert.Equal(27, gear.Length);
        Assert.All(CertificateTemplateCatalog.Items.Where(item => item.Gear), item => Assert.Equal("gear", item.Template));
    }

    [Fact]
    public void TemplateKeysAreUniqueInsideEachTemplate()
    {
        foreach (var template in CertificateTemplateCatalog.Templates)
        {
            Assert.Equal(template.Fields.Count, template.Fields.Select(field => field.Key).Distinct().Count());
            Assert.Equal(template.Checklist.Count, template.Checklist.Select(section => section.Key).Distinct().Count());
            var paths = template.ChecklistPaths.ToArray();
            Assert.Equal(paths.Length, paths.Distinct().Count());
            Assert.All(template.Checklist, section => Assert.NotEmpty(section.Items));
            Assert.InRange(template.ChecklistLeft ?? 0, 0, template.Checklist.Count);
        }
    }

    [Fact]
    public void EveryItemTableShowsTheInspectedItemAndEachFieldOnce()
    {
        foreach (var template in CertificateTemplateCatalog.Templates)
        {
            var laidOut = template.Layout.SelectMany(column => column).ToArray();
            var expected = template.Fields.Select(field => field.Key).Append("inspectedItem").Distinct().Order().ToArray();
            Assert.Equal(expected, laidOut.Order().ToArray());
            // Every template can be divided into several certificates, so each one has the serial numbers.
            Assert.Contains("serialNumber", laidOut);
        }
    }

    [Fact]
    public void TheTechnicalFieldsFollowTheSourceForms()
    {
        string[] Keys(string name) => CertificateTemplateCatalog.Resolve(name).Template.Fields.Select(field => field.Key).ToArray();
        TemplateField Field(string name, string key) => CertificateTemplateCatalog.Resolve(name).Template.Fields.Single(field => field.Key == key);

        Assert.Equal(["manufacturer", "quantity", "swl", "serialNumber", "description"], Keys("Eye Bolt"));
        Assert.Equal(["description", "swl", "quantity", "serialNumber"], Keys("Air Compressor"));
        Assert.DoesNotContain("swl", Keys("Dump Truck"));
        Assert.Contains("inspectedItem", Keys("Vehicle"));
        Assert.Equal("m", Field("Tower Crane", "boomLength").Unit);
        Assert.Equal("Tower Height:", Field("Tower Crane", "towerHeight").Label);
        Assert.Equal("Function Test Accept", Field("Elevator", "lockingDevices").Default);
        Assert.Equal(["allowableDeflection", "actualDeflection"], Field("Gantry Crane", "allowableActualDeflection").From);
        Assert.Equal("Truck trailer Identification", Field("Trailer Truck", "serialNumber").Label);
    }
}
