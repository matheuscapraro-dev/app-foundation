using Foundation.Domain;

namespace Foundation.Labels;

/// <param name="GroupId">O grupo; nulo numa etiqueta solta.</param>
/// <param name="UsageCount">Em quantos registros a etiqueta está.</param>
public sealed record LabelResponse(Guid Id, string Name, PaletteColor Color, Guid? GroupId, int UsageCount);

/// <param name="Selection">Quantas etiquetas do grupo um registro pode ter.</param>
/// <param name="Scopes">Os escopos do app em que o grupo vale.</param>
/// <param name="Required">O registro precisa de uma etiqueta do grupo nos momentos que o app cobra.</param>
public sealed record LabelGroupResponse(Guid Id, string Name, LabelSelection Selection, IReadOnlyList<string> Scopes, bool Required);

/// <summary>Tudo o que a empresa tem de etiquetas, de uma vez: são poucas e toda tela que etiqueta precisa delas.</summary>
/// <param name="Scopes">Os escopos do app, na ordem da tela.</param>
/// <param name="MaxPerItem">Quantas etiquetas um registro tem no máximo.</param>
public sealed record LabelCatalogResponse(
    IReadOnlyList<LabelScope> Scopes,
    IReadOnlyList<LabelGroupResponse> Groups,
    IReadOnlyList<LabelResponse> Labels,
    int MaxPerItem);

/// <summary>Criar ou alterar uma etiqueta: nome e cor (o grupo, quando há, vem do endereço).</summary>
public sealed record LabelInput(string Name, PaletteColor Color);

/// <summary>O que define um grupo; igual para criar e para alterar.</summary>
/// <param name="Name">Como a equipe chama o grupo ("Segmento").</param>
/// <param name="Selection">Uma etiqueta só (vira um "tipo") ou várias.</param>
/// <param name="Scopes">Os escopos do app em que o grupo vale.</param>
/// <param name="Required">Exigir uma etiqueta do grupo nos momentos que o app cobra.</param>
public sealed record LabelGroupInput(string Name, LabelSelection Selection, IReadOnlyList<string> Scopes, bool Required);
