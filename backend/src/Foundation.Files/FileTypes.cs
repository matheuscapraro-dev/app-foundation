using System.Text;

namespace Foundation.Files;

/// <summary>
/// Os tipos de arquivo que o app conhece: a extensão de cada um, o tipo MIME canônico e como os
/// primeiros bytes de um arquivo verdadeiro desse tipo começam. É por aqui que se confere que um
/// "contrato.pdf" é mesmo um PDF, e não um executável renomeado.
/// </summary>
/// <remarks>
/// Tabela própria em vez de uma biblioteca de detecção: os usos só aceitam uma lista curta de tipos,
/// e cada um precisa de uma regra clara e provada. Tipo novo entra aqui (uma linha em <see cref="Known"/>), numa versão da plataforma.
/// </remarks>
public static class FileTypes
{
    /// <summary>Quantos bytes do começo do arquivo bastam para reconhecer o tipo.</summary>
    public const int SampleSize = 4096;

    public static readonly FileType Pdf = new("application/pdf", [".pdf"], FileSignature.Pdf, "PDF");
    public static readonly FileType Png = new("image/png", [".png"], FileSignature.Png, "PNG");
    public static readonly FileType Jpeg = new("image/jpeg", [".jpg", ".jpeg"], FileSignature.Jpeg, "JPG");
    public static readonly FileType Gif = new("image/gif", [".gif"], FileSignature.Gif, "GIF");
    public static readonly FileType Webp = new("image/webp", [".webp"], FileSignature.Webp, "WEBP");
    public static readonly FileType Heic = new("image/heic", [".heic", ".heif"], FileSignature.Heic, "HEIC");
    public static readonly FileType Docx = new("application/vnd.openxmlformats-officedocument.wordprocessingml.document", [".docx"], FileSignature.Zip, "DOCX");
    public static readonly FileType Xlsx = new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [".xlsx"], FileSignature.Zip, "XLSX");
    public static readonly FileType Pptx = new("application/vnd.openxmlformats-officedocument.presentationml.presentation", [".pptx"], FileSignature.Zip, "PPTX");
    public static readonly FileType Doc = new("application/msword", [".doc"], FileSignature.Ole, "DOC");
    public static readonly FileType Xls = new("application/vnd.ms-excel", [".xls"], FileSignature.Ole, "XLS");
    public static readonly FileType Ppt = new("application/vnd.ms-powerpoint", [".ppt"], FileSignature.Ole, "PPT");
    public static readonly FileType Odt = new("application/vnd.oasis.opendocument.text", [".odt"], FileSignature.Zip, "ODT");
    public static readonly FileType Ods = new("application/vnd.oasis.opendocument.spreadsheet", [".ods"], FileSignature.Zip, "ODS");
    public static readonly FileType Odp = new("application/vnd.oasis.opendocument.presentation", [".odp"], FileSignature.Zip, "ODP");
    public static readonly FileType Zip = new("application/zip", [".zip"], FileSignature.Zip, "ZIP");
    public static readonly FileType Text = new("text/plain", [".txt"], FileSignature.Text, "TXT");
    public static readonly FileType Csv = new("text/csv", [".csv"], FileSignature.Text, "CSV");
    public static readonly FileType Mp4 = new("video/mp4", [".mp4"], FileSignature.IsoMedia, "MP4");
    public static readonly FileType Mov = new("video/quicktime", [".mov"], FileSignature.IsoMedia, "MOV");
    public static readonly FileType ThreeGp = new("video/3gpp", [".3gp"], FileSignature.IsoMedia, "3GP");
    public static readonly FileType Mp3 = new("audio/mpeg", [".mp3"], FileSignature.Mp3, "MP3");
    public static readonly FileType M4a = new("audio/mp4", [".m4a"], FileSignature.IsoMedia, "M4A");
    public static readonly FileType Aac = new("audio/aac", [".aac"], FileSignature.Adts, "AAC");
    public static readonly FileType Ogg = new("audio/ogg", [".ogg", ".opus", ".oga"], FileSignature.Ogg, "OGG");
    public static readonly FileType Amr = new("audio/amr", [".amr"], FileSignature.Amr, "AMR");

    // Projeto (arquitetura e engenharia). Nenhum é "image/": o navegador nunca tenta mostrá-los.
    public static readonly FileType Dwg = new("application/acad", [".dwg"], FileSignature.Dwg, "DWG");
    public static readonly FileType Dxf = new("application/dxf", [".dxf"], FileSignature.Dxf, "DXF");
    public static readonly FileType Ifc = new("application/x-step", [".ifc"], FileSignature.Step, "IFC");
    public static readonly FileType Skp = new("application/vnd.sketchup.skp", [".skp"], FileSignature.SketchUp, "SKP");
    public static readonly FileType Rvt = new("application/x-revit", [".rvt", ".rfa"], FileSignature.Ole, "RVT");
    public static readonly FileType SevenZip = new("application/x-7z-compressed", [".7z"], FileSignature.SevenZip, "7Z");
    public static readonly FileType Rar = new("application/x-rar-compressed", [".rar"], FileSignature.Rar, "RAR");

    // Modelos 3D de engenharia (CAD e malhas). O STEP tem tipo próprio, separado do IFC (que também é STEP
    // por dentro): a extensão decide qual é.
    public static readonly FileType Step = new("model/step", [".step", ".stp"], FileSignature.Step, "STEP");
    public static readonly FileType Iges = new("model/iges", [".igs", ".iges"], FileSignature.Iges, "IGES");
    public static readonly FileType Brep = new("model/x-brep", [".brep", ".brp"], FileSignature.Brep, "BREP");
    public static readonly FileType Rhino = new("model/x-3dm", [".3dm"], FileSignature.Rhino, "3DM");
    public static readonly FileType SolidWorksPart = new("model/x-sldprt", [".sldprt"], FileSignature.SolidWorks, "SLDPRT");
    public static readonly FileType Stl = new("model/stl", [".stl"], FileSignature.Stl, "STL");
    public static readonly FileType Obj = new("model/obj", [".obj"], FileSignature.Text, "OBJ");
    public static readonly FileType ThreeMf = new("model/3mf", [".3mf"], FileSignature.Zip, "3MF");
    public static readonly FileType Ply = new("model/x-ply", [".ply"], FileSignature.Ply, "PLY");

    /// <summary>Documentos de escritório, PDF e texto: o que costuma ir anexado a um registro.</summary>
    public static readonly IReadOnlyList<FileType> Documents = [Pdf, Docx, Doc, Xlsx, Xls, Pptx, Ppt, Odt, Ods, Odp, Csv, Text];

    /// <summary>As imagens que o navegador mostra (e as do iPhone).</summary>
    public static readonly IReadOnlyList<FileType> Images = [Png, Jpeg, Gif, Webp, Heic];

    /// <summary>Os modelos 3D de engenharia: os de CAD (STEP, IGES, BREP, 3DM, IFC, SLDPRT) e as malhas (STL, OBJ, 3MF, PLY).</summary>
    public static readonly IReadOnlyList<FileType> Models3D = [Step, Iges, Brep, Rhino, Ifc, SolidWorksPart, Stl, Obj, ThreeMf, Ply];

    /// <summary>Os desenhos técnicos em 2D (DXF e DWG).</summary>
    public static readonly IReadOnlyList<FileType> Drawings = [Dxf, Dwg];

    public static readonly IReadOnlyList<FileType> Known =
        [Pdf, Png, Jpeg, Gif, Webp, Heic, Docx, Xlsx, Pptx, Doc, Xls, Ppt, Odt, Ods, Odp, Zip, Text, Csv, Mp4, Mov, ThreeGp, Mp3, M4a, Aac, Ogg, Amr,
         Dwg, Dxf, Ifc, Skp, Rvt, SevenZip, Rar, Step, Iges, Brep, Rhino, SolidWorksPart, Stl, Obj, ThreeMf, Ply];

    /// <summary>
    /// O tipo de um arquivo enviado. O que o navegador diz vale quando é um tipo conhecido; se vier
    /// vazio, genérico ou contraditório com a extensão (o Windows chama CSV de "vnd.ms-excel"), a
    /// extensão decide. Nulo: o app não conhece esse tipo.
    /// </summary>
    public static FileType? Resolve(string fileName, string? declaredContentType)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var byExtension = Known.FirstOrDefault(type => type.Extensions.Contains(extension));
        var declared = declaredContentType?.Split(';')[0].Trim().ToLowerInvariant();
        var byDeclared = Known.FirstOrDefault(type => type.ContentType == declared);

        return byExtension ?? byDeclared;
    }

    /// <summary>Os primeiros bytes são de um arquivo deste tipo?</summary>
    public static bool Matches(FileType type, ReadOnlySpan<byte> head) => type.Signature switch
    {
        FileSignature.Pdf => head.StartsWith("%PDF-"u8),
        FileSignature.Png => head.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        FileSignature.Jpeg => head.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
        FileSignature.Gif => head.StartsWith("GIF87a"u8) || head.StartsWith("GIF89a"u8),
        FileSignature.Webp => head.Length >= 12 && head.StartsWith("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8),
        FileSignature.Heic => IsoBrand(head) is "heic" or "heix" or "hevc" or "heim" or "heis" or "mif1" or "msf1",
        FileSignature.IsoMedia => IsoBrand(head) is not null and not ("heic" or "heix" or "hevc" or "heim" or "heis" or "mif1" or "msf1"),
        FileSignature.Zip => head.StartsWith("PK\u0003\u0004"u8) || head.StartsWith("PK\u0005\u0006"u8),
        FileSignature.Ole => IsOle(head),
        FileSignature.Text => IsText(head),
        // MP3 com etiqueta ID3 no começo, ou já o primeiro quadro (sincronismo 0xFFE, camada III).
        FileSignature.Mp3 => head.StartsWith("ID3"u8) || (head.Length >= 2 && head[0] == 0xFF && (head[1] & 0xE6) == 0xE2),
        // AAC solto (ADTS): sincronismo 0xFFF, camada 00.
        FileSignature.Adts => head.Length >= 2 && head[0] == 0xFF && (head[1] & 0xF6) == 0xF0,
        FileSignature.Ogg => head.StartsWith("OggS"u8),
        FileSignature.Amr => head.StartsWith("#!AMR"u8),
        // DWG começa pela versão do AutoCAD: "AC1012" a "AC1032".
        FileSignature.Dwg => head.StartsWith("AC10"u8),
        // DXF em texto (grupos de código, com a primeira SECTION logo no começo) ou o binário, que se anuncia.
        FileSignature.Dxf => head.StartsWith("AutoCAD Binary DXF"u8) || (IsText(head) && head.IndexOf("SECTION"u8) >= 0),
        // STEP e IFC: ISO 10303-21 em texto.
        FileSignature.Step => head.StartsWith("ISO-10303-21;"u8),
        // IGES: linhas de 80 colunas em texto; a 73ª diz a seção, e o arquivo começa pela de início (S), ou
        // pela de opções (F) ou global (G) quando não tem comentário.
        FileSignature.Iges => IsText(head) && head.Length >= 73 && head[72] is (byte)'S' or (byte)'F' or (byte)'G',
        // BREP do Open CASCADE, em texto ("CASCADE Topology V1") ou binário ("Open CASCADE Topology V1").
        FileSignature.Brep => head.IndexOf("CASCADE Topology"u8) >= 0,
        // Rhino (3DM): o cabeçalho fixo do openNURBS.
        FileSignature.Rhino => head.StartsWith("3D Geometry File Format "u8),
        // SolidWorks: até o 2014, um documento OLE; do 2015 em diante, seções que começam por esta marca, a
        // primeira logo depois de um cabeçalho curto e variável.
        FileSignature.SolidWorks => IsOle(head) || head[..Math.Min(head.Length, 256)].IndexOf((ReadOnlySpan<byte>)[0x14, 0x00, 0x06, 0x00, 0x08, 0x00]) >= 0,
        // STL não tem assinatura: o de texto começa por "solid"; o binário tem 80 bytes livres e a contagem de
        // triângulos. Recusa ao menos o que é claramente outra coisa (executável, ZIP, PDF).
        FileSignature.Stl => IsText(head) ? head.TrimStart(" \t\r\n"u8).StartsWith("solid"u8) : head.Length >= 84 && !LooksLikeOtherBinary(head),
        // PLY: "ply" na primeira linha.
        FileSignature.Ply => head.StartsWith("ply\n"u8) || head.StartsWith("ply\r\n"u8),
        // SketchUp: um cabeçalho em UTF-16 com o nome do programa.
        FileSignature.SketchUp => head.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE, 0xFF])
            && head.IndexOf((ReadOnlySpan<byte>)[0x53, 0, 0x6B, 0, 0x65, 0, 0x74, 0, 0x63, 0, 0x68, 0, 0x55, 0, 0x70, 0]) >= 0,
        FileSignature.SevenZip => head.StartsWith((ReadOnlySpan<byte>)[0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C]),
        // RAR 4 e RAR 5 começam igual: "Rar!" seguido de 0x1A 0x07.
        FileSignature.Rar => head.StartsWith((ReadOnlySpan<byte>)[0x52, 0x61, 0x72, 0x21, 0x1A, 0x07]),
        _ => false,
    };

    /// <summary>Executável, biblioteca, ZIP ou PDF: o que um arquivo sem assinatura própria (STL) não pode ser.</summary>
    private static bool LooksLikeOtherBinary(ReadOnlySpan<byte> head) =>
        head.StartsWith("MZ"u8) || head.StartsWith((ReadOnlySpan<byte>)[0x7F, 0x45, 0x4C, 0x46]) || head.StartsWith("PK"u8) || head.StartsWith("%PDF-"u8)
        || head.StartsWith((ReadOnlySpan<byte>)[0xCA, 0xFE, 0xBA, 0xBE]) || head.StartsWith((ReadOnlySpan<byte>)[0xCF, 0xFA, 0xED, 0xFE]);

    /// <summary>Documento composto da Microsoft (Office antigo, Revit, SolidWorks antigo).</summary>
    private static bool IsOle(ReadOnlySpan<byte> head) => head.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]);

    /// <summary>A marca de um arquivo ISO (MP4, MOV, HEIC): os 4 bytes depois de "ftyp".</summary>
    private static string? IsoBrand(ReadOnlySpan<byte> head) =>
        head.Length >= 12 && head[4..8].SequenceEqual("ftyp"u8) ? Encoding.ASCII.GetString(head[8..12]).Trim() : null;

    /// <summary>
    /// Texto: UTF-8 válido (o corte da amostra pode partir o último caractere) e sem bytes nulos nem
    /// de controle além de tabulação e quebras de linha. Um BOM no começo é aceito.
    /// </summary>
    private static bool IsText(ReadOnlySpan<byte> head)
    {
        foreach (var value in head)
        {
            if (value is < 0x09 or (> 0x0D and < 0x20) && value != 0x1B)
            {
                return false;
            }
        }

        var decoder = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetDecoder();
        try
        {
            var chars = new char[head.Length];
            decoder.Convert(head, chars, flush: false, out _, out _, out _);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}

/// <summary>Um tipo de arquivo que o app sabe conferir.</summary>
/// <param name="Label">Como a tela fala do tipo ("PDF", "DOCX").</param>
public sealed record FileType(string ContentType, IReadOnlyList<string> Extensions, FileSignature Signature, string Label);

/// <summary>Como reconhecer um tipo pelos primeiros bytes.</summary>
public enum FileSignature
{
    Pdf,
    Png,
    Jpeg,
    Gif,
    Webp,
    Heic,
    IsoMedia,
    Zip,
    Ole,
    Text,
    Mp3,
    Adts,
    Ogg,
    Amr,
    Dwg,
    Dxf,
    Step,
    SketchUp,
    SevenZip,
    Rar,
    Iges,
    Brep,
    Rhino,
    Stl,
    Ply,
    SolidWorks,
}
