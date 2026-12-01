// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The app's Portuguese (<c>pt</c>) is European Portuguese: no resource value uses words or forms that only Brazilian Portuguese uses.
/// The list holds unambiguous Brazilian forms only (e.g. not "arquivo", which is also the European word for an archive, and not
/// "salvo", which also means "except").
/// </summary>
public sealed class PortugueseResourceTests
{
    /// <summary>Brazilian-only words with their European Portuguese form (whole words, case-insensitive).</summary>
    private static readonly (string Brazilian, string European)[] BrazilianWords =
    [
        ("arquivos", "ficheiros"),
        ("usuário", "utilizador"), ("usuários", "utilizadores"), ("usuária", "utilizadora"),
        ("tela", "ecrã"), ("telas", "ecrãs"),
        ("salvar", "guardar"), ("salvando", "a guardar"),
        ("baixar", "transferir"), ("baixando", "a transferir"), ("baixado", "transferido"),
        ("você", "(no pronoun, or o/a senhor/a)"), ("vocês", "(no pronoun)"),
        ("registro", "registo"), ("registros", "registos"), ("registrar", "registar"), ("registrado", "registado"), ("registradas", "registadas"),
        ("contato", "contacto"), ("contatos", "contactos"), ("conosco", "connosco"),
        ("banco de dados", "base de dados"), ("bancos de dados", "bases de dados"),
        ("conexão", "ligação"), ("conexões", "ligações"),
        ("senha", "palavra-passe"), ("senhas", "palavras-passe"),
        ("compartilhar", "partilhar"), ("compartilhado", "partilhado"), ("compartilhadas", "partilhadas"), ("compartilhamento", "partilha"),
        ("gerenciar", "gerir"), ("gerenciamento", "gestão"),
        ("aplicativo", "aplicação"), ("celular", "telemóvel"), ("equipe", "equipa"), ("deletar", "eliminar"), ("acessar", "aceder"),
        ("planejamento", "planeamento"), ("monitoramento", "monitorização"), ("treinamento", "formação"),
        ("escopo", "âmbito"), ("requisição", "pedido"), ("buscadores", "motores de pesquisa"), ("curtidas", "gostos"),
        ("somente leitura", "só de leitura"), ("ao invés de", "em vez de"),
        ("detectar", "detetar"), ("detectado", "detetado"), ("anônimo", "anónimo"), ("econômico", "económico"),
        // Progressive gerunds: European Portuguese says "a ler", "a carregar", ...
        ("lendo", "a ler"), ("carregando", "a carregar"), ("pensando", "a pensar"), ("aguardando", "a aguardar"),
        ("preparando", "a preparar"), ("testando", "a testar"), ("consultando", "a consultar"), ("processando", "a processar"),
        ("enviando", "a enviar"), ("gerando", "a gerar"), ("instalando", "a instalar"), ("atualizando", "a atualizar"),
        ("indexando", "a indexar"), ("verificando", "a verificar"), ("executando", "a executar"),
    ];

    /// <summary>The word (or phrase, any whitespace between its words) on its own, not inside a longer word or hyphenated compound.</summary>
    private static Regex WholeWord(string word) =>
        new(@"(?<![\p{L}\p{N}-])" + Regex.Escape(word).Replace(@"\ ", @"\s+", StringComparison.Ordinal) + @"(?![\p{L}\p{N}-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static IReadOnlyList<string> PortugueseResourceFiles()
    {
        var files = Directory.EnumerateFiles(Path.Combine(TestHost.RepositoryRoot(), "src"), "*.pt.resx", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        Assert.Contains(files, f => Path.GetFileName(f) == "SharedResource.pt.resx");
        Assert.Contains(files, f => Path.GetFileName(f) == "ApiDocs.pt.resx");
        return files;
    }

    [Fact]
    public void Portuguese_resources_use_european_portuguese_words()
    {
        var patterns = BrazilianWords.Select(w => (w.Brazilian, w.European, Regex: WholeWord(w.Brazilian))).ToList();
        var hits = new List<string>();
        foreach (var file in PortugueseResourceFiles())
        {
            foreach (var data in XDocument.Load(file).Root!.Elements("data"))
            {
                var text = (string?)data.Element("value") ?? "";
                hits.AddRange(patterns.Where(p => p.Regex.IsMatch(text))
                    .Select(p => $"{Path.GetFileName(file)} {(string?)data.Attribute("name")}: \"{p.Brazilian}\" (European: \"{p.European}\")"));
            }
        }
        Assert.True(hits.Count == 0, "Brazilian Portuguese in the European Portuguese resources:" + Environment.NewLine + string.Join(Environment.NewLine, hits));
    }

    [Theory]
    [InlineData("A carregar o modelo", false)]
    [InlineData("Carregando o modelo", true)]
    [InlineData("O Banco de dados de gestão", true)]
    [InlineData("A base de dados de gestão", false)]
    [InlineData("Exportar o arquivo ZIP", false)] // an archive is "arquivo" in European Portuguese too
    [InlineData("Ficheiros ocultos, salvo configuração em contrário", false)] // "salvo" = except
    [InlineData("O telão", false)] // whole words only
    [InlineData("incluindo os testes", false)] // an adverbial gerund is European Portuguese too
    public void The_check_finds_brazilian_forms_without_false_positives(string text, bool brazilian)
    {
        Assert.Equal(brazilian, BrazilianWords.Any(w => WholeWord(w.Brazilian).IsMatch(text)));
    }
}
