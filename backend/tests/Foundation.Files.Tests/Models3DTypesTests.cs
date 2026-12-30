using System.Text;

namespace Foundation.Files.Tests;

/// <summary>Os modelos 3D de engenharia: a extensão dá o tipo, e os primeiros bytes confirmam.</summary>
public sealed class Models3DTypesTests
{
    public static TheoryData<string, string> Valid => new()
    {
        { "suporte.step", "ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION(('peça'),'2;1');\nENDSEC;\n" },
        { "suporte.stp", "ISO-10303-21;\nHEADER;\nENDSEC;\n" },
        { "flange.igs", IgesStart() },
        { "eixo.brep", "DBRep_DrawableShape\n\nCASCADE Topology V1, (c) Matra-Datavision\nLocations 0\n" },
        { "casco.stl", "solid peca\n  facet normal 0 0 1\n    outer loop\n" },
        { "malha.obj", "# exportado\nv 0 0 0\nv 1 0 0\nf 1 2 3\n" },
        { "nuvem.ply", "ply\nformat ascii 1.0\nelement vertex 3\nend_header\n" },
        { "modelo.3dm", "3D Geometry File Format        3\n" },
    };

    [Theory]
    [MemberData(nameof(Valid))]
    public void A_true_3d_file_is_recognized_by_extension_and_content(string fileName, string content)
    {
        var type = FileTypes.Resolve(fileName, "application/octet-stream");

        Assert.NotNull(type);
        Assert.Contains(type, FileTypes.Models3D);
        Assert.True(FileTypes.Matches(type, Encoding.UTF8.GetBytes(content)));
    }

    [Fact]
    public void Step_and_ifc_share_the_content_but_the_extension_decides()
    {
        Assert.Same(FileTypes.Step, FileTypes.Resolve("peca.step", "application/x-step"));
        Assert.Same(FileTypes.Ifc, FileTypes.Resolve("obra.ifc", "application/x-step"));
    }

    [Fact]
    public void A_binary_stl_passes_but_an_executable_renamed_to_stl_does_not()
    {
        var binary = new byte[84 + 50];
        binary[80] = 1;
        var executable = new byte[200];
        executable[0] = (byte)'M';
        executable[1] = (byte)'Z';

        Assert.True(FileTypes.Matches(FileTypes.Stl, binary));
        Assert.False(FileTypes.Matches(FileTypes.Stl, executable));
    }

    [Fact]
    public void A_solidworks_part_is_recognized_in_both_storage_formats()
    {
        // Os primeiros bytes de peças reais (NIST, SolidWorks 2018): o cabeçalho muda, a marca da seção não.
        var current = Convert.FromHexString("F2FAAB67000000049251EDFCD8140006000800DFD8E233CA");
        var ole = Convert.FromHexString("D0CF11E0A1B11AE10000000000000000");

        Assert.Same(FileTypes.SolidWorksPart, FileTypes.Resolve("suporte.SLDPRT", "application/octet-stream"));
        Assert.Contains(FileTypes.SolidWorksPart, FileTypes.Models3D);
        Assert.True(FileTypes.Matches(FileTypes.SolidWorksPart, current));
        Assert.True(FileTypes.Matches(FileTypes.SolidWorksPart, ole));
        Assert.False(FileTypes.Matches(FileTypes.SolidWorksPart, "PK\u0003\u0004 renomeado"u8));
        Assert.False(FileTypes.Matches(FileTypes.SolidWorksPart, []));
    }

    [Theory]
    [InlineData("suporte.step", "%PDF-1.7 renomeado")]
    [InlineData("flange.igs", "texto curto sem as colunas do IGES")]
    [InlineData("nuvem.ply", "outra coisa")]
    [InlineData("modelo.3dm", "PK\u0003\u0004")]
    public void A_file_renamed_to_a_3d_extension_is_refused(string fileName, string content)
    {
        var type = FileTypes.Resolve(fileName, null)!;

        Assert.False(FileTypes.Matches(type, Encoding.UTF8.GetBytes(content)));
    }

    private static string IgesStart() =>
        "Peca exportada".PadRight(72) + "S      1\n" + "1H,,1H;,4Hpeca".PadRight(72) + "G      1\n";
}
