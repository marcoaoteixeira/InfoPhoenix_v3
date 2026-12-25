using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Nameless.InfoPhoenix.Web.Resources;

namespace Nameless.InfoPhoenix.Web.Indexing;

public class SearchSentenceTests(InfoPhoenixWebFactory factory) : IClassFixture<InfoPhoenixWebFactory> {
    // Search, sentence and what the fields "Expressão exata", "Contém parte da palavra" and "Deixar de fora" show.
    public static TheoryData<string, string, string, string, string> Searches => new() {
        { "contrato %alug% -garagem", "Documentos com \"contrato\" ou com palavras que contêm \"alug\", sem \"garagem\".", "", "alug", "garagem" },
        { "contrato", "Documentos com \"contrato\".", "", "", "" },
        { "Contrato de aluguel, casa", "Documentos com \"Contrato\", \"aluguel,\" ou \"casa\".", "", "", "" },
        { "\"casa de praia\" finalizado", "Documentos com \"casa de praia\" ou \"finalizado\".", "casa de praia", "", "" },
        { "\"casa de praia\" x \"rua tal\"", "Documentos com \"casa de praia\", \"x\" ou \"rua tal\".", "\"casa de praia\" \"rua tal\"", "", "" },
        { "contra%", "Documentos com palavras que começam com \"contra\".", "", "", "" },
        { "%ilha", "Documentos com palavras que terminam com \"ilha\".", "", "", "" },
        { "con%ato", "Documentos com palavras que começam com \"con\" e terminam com \"ato\".", "", "", "" },
        { "a%b%c", "Documentos com palavras na forma \"a%b%c\".", "", "", "" },
        { "guarda-%", "Documentos com \"guarda-\".", "", "", "" },
        { "guarda-ch%", "Documentos com palavras na forma \"guarda-ch%\".", "", "", "" },
        { "guarda-chuva", "Documentos com \"guarda-chuva\".", "", "", "" },
        { "%contrat% %alug% casa", "Documentos com palavras que contêm \"contrat\", \"alug\" ou com \"casa\".", "", "contrat alug", "" },
        { "casa %contrat% %alug%", "Documentos com \"casa\", com palavras que contêm \"contrat\" ou \"alug\".", "", "contrat alug", "" },
        { "-garagem", "Todos os documentos sem \"garagem\".", "", "", "garagem" },
        { "-garagem -\"casa de praia\" -contrat%", "Todos os documentos sem \"garagem\", sem \"casa de praia\" e sem palavras que começam com \"contrat\".", "", "", "garagem \"casa de praia\" contrat%" },
        { "alvo Alvo alvos", "Documentos com \"alvo\" ou \"alvos\".", "", "", "" },
        { "contrato -contrato", "Documentos com \"contrato\", sem \"contrato\".", "", "", "contrato" },
        { "contrato \"casa de", "Documentos com \"contrato\" ou \"casa\".", "", "", "" },
        { "+(a;b) <i>", "Documentos com \"b\" ou \"<i>\".", "", "", "" },
        { "de", "", "", "", "" },
        { "-de", "", "", "", "de" },
        { "% - \"\" -% -", "", "", "", "" },
        { "", "", "", "", "" },
        // The punctuation at the ends of a term with % is not part of what is found.
        { "%alug%, casa", "Documentos com palavras que contêm \"alug\" ou com \"casa\".", "", "", "" },
        { "contrat%.", "Documentos com palavras que começam com \"contrat\".", "", "", "" },
        { "a%b%c, d%e%f", "Documentos com palavras na forma \"a%b%c\" ou \"d%e%f\".", "", "", "" },
        { "{0} casa", "Documentos com \"{0}\" ou \"casa\".", "", "", "" },
        { "- garagem", "Documentos com \"garagem\".", "", "", "" },
        { "contrato contratos", "Documentos com \"contrato\".", "", "", "" },
        { "\"contrat%\"", "Documentos com \"contrat%\".", "contrat%", "", "" },
        { "a%b%c d%e%f", "Documentos com palavras na forma \"a%b%c\" ou \"d%e%f\".", "", "", "" },
        { "casa -\"\"", "Documentos com \"casa\".", "", "", "" },
        // A word joiner, as one copied from the help, does not change the search.
        { "garagem \u2060garagem", "Documentos com \"garagem\".", "", "", "" },
        { "-\u2060garagem", "Todos os documentos sem \"\u2060garagem\".", "", "", "\u2060garagem" }
    };

    [Theory]
    [MemberData(nameof(Searches))]
    public void Create_GivesTheSentenceAndTheFieldsShowTheirTerms(string search, string sentence, string expression, string part, string excluded) {
        Assert.Equal((sentence, expression, part, excluded),
            (Create(search), SearchField.Expression.Read(search), SearchField.Part.Read(search), SearchField.Excluded.Read(search)));
    }

    [Theory]
    [MemberData(nameof(Searches))]
    public void Write_WithWhatTheFieldShows_DoesNotChangeTheSearch(string search, string sentence, string expression, string part, string excluded) {
        foreach (var (field, value) in new[] { (SearchField.Expression, expression), (SearchField.Part, part), (SearchField.Excluded, excluded) }) {
            Assert.Equal(sentence, Create(field.Write(search, value)));
        }

        Assert.Equal(sentence.Length > 0, SearchService.HasTerms(search));
    }

    private string Create(string search) => SearchSentence.Create(search, factory.Services.GetRequiredService<IStringLocalizer<Strings>>());
}
