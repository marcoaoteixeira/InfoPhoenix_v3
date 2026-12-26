using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor;
using Nameless.InfoPhoenix.Web.Indexing;
using Nameless.InfoPhoenix.Web.Resources;

namespace Nameless.InfoPhoenix.Web.Components.Pages;

public class IndexingMessageTests(InfoPhoenixWebFactory factory) : IClassFixture<InfoPhoenixWebFactory> {
    private IStringLocalizer<Strings> Localizer => factory.Services.GetRequiredService<IStringLocalizer<Strings>>();

    [Theory]
    [InlineData(false, 1, 1, 1, 0, 0, Severity.Success,
                "Indexação concluída: 1 arquivo indexado, 1 arquivo removido da pesquisa, 1 arquivo sem alterações.")]
    [InlineData(false, 2, 2, 2, 0, 0, Severity.Success,
                "Indexação concluída: 2 arquivos indexados, 2 arquivos removidos da pesquisa, 2 arquivos sem alterações.")]
    [InlineData(false, 0, 0, 1, 0, 0, Severity.Success,
                "Indexação concluída: 1 arquivo sem alterações.")]
    [InlineData(false, 0, 0, 2, 0, 0, Severity.Success,
                "Indexação concluída: 2 arquivos sem alterações.")]
    [InlineData(false, 0, 1, 0, 0, 0, Severity.Success,
                "Indexação concluída: 1 arquivo removido da pesquisa.")]
    [InlineData(false, 0, 3, 0, 0, 0, Severity.Success,
                "Indexação concluída: 3 arquivos removidos da pesquisa.")]
    [InlineData(false, 1, 0, 0, 1, 0, Severity.Warning,
                "Indexação concluída: 1 arquivo indexado. 1 arquivo não pôde ser lido ou copiado para o banco de dados. O InfoPhoenix vai tentar de novo na próxima indexação. Para ver o nome, clique no ícone do InfoPhoenix perto do relógio e escolha \"Ver logs da aplicação\" > \"Web\".")]
    [InlineData(false, 2, 0, 0, 2, 0, Severity.Warning,
                "Indexação concluída: 2 arquivos indexados. 2 arquivos não puderam ser lidos ou copiados para o banco de dados. O InfoPhoenix vai tentar de novo na próxima indexação. Para ver os nomes, clique no ícone do InfoPhoenix perto do relógio e escolha \"Ver logs da aplicação\" > \"Web\".")]
    [InlineData(false, 0, 0, 0, 2, 0, Severity.Warning,
                "Indexação concluída. 2 arquivos não puderam ser lidos ou copiados para o banco de dados. O InfoPhoenix vai tentar de novo na próxima indexação. Para ver os nomes, clique no ícone do InfoPhoenix perto do relógio e escolha \"Ver logs da aplicação\" > \"Web\".")]
    [InlineData(false, 0, 0, 0, 0, 1, Severity.Success,
                "Indexação concluída. 1 arquivo foi ignorado porque este tipo ainda não é aceito.")]
    [InlineData(false, 0, 0, 0, 0, 2, Severity.Success,
                "Indexação concluída. 2 arquivos foram ignorados porque estes tipos ainda não são aceitos.")]
    [InlineData(false, 0, 0, 2, 0, 2, Severity.Success,
                "Indexação concluída: 2 arquivos sem alterações. 2 arquivos foram ignorados porque estes tipos ainda não são aceitos.")]
    [InlineData(false, 0, 0, 0, 0, 0, Severity.Success,
                "Indexação concluída. Não há arquivos nesta pasta. As subpastas não são indexadas.")]
    [InlineData(true, 1, 0, 0, 0, 0, Severity.Info,
                "Indexação interrompida: 1 arquivo indexado. Clique em \"Indexar\" para continuar.")]
    [InlineData(true, 2, 0, 0, 0, 0, Severity.Info,
                "Indexação interrompida: 2 arquivos indexados. Clique em \"Indexar\" para continuar.")]
    [InlineData(true, 0, 0, 0, 0, 0, Severity.Info,
                "Indexação interrompida. Clique em \"Indexar\" para continuar.")]
    [InlineData(true, 1, 1, 1, 1, 1, Severity.Warning,
                "Indexação interrompida: 1 arquivo indexado, 1 arquivo removido da pesquisa, 1 arquivo sem alterações. 1 arquivo não pôde ser lido ou copiado para o banco de dados. O InfoPhoenix vai tentar de novo na próxima indexação. Para ver o nome, clique no ícone do InfoPhoenix perto do relógio e escolha \"Ver logs da aplicação\" > \"Web\". 1 arquivo foi ignorado porque este tipo ainda não é aceito. Clique em \"Indexar\" para continuar.")]
    [InlineData(true, 2, 2, 2, 2, 2, Severity.Warning,
                "Indexação interrompida: 2 arquivos indexados, 2 arquivos removidos da pesquisa, 2 arquivos sem alterações. 2 arquivos não puderam ser lidos ou copiados para o banco de dados. O InfoPhoenix vai tentar de novo na próxima indexação. Para ver os nomes, clique no ícone do InfoPhoenix perto do relógio e escolha \"Ver logs da aplicação\" > \"Web\". 2 arquivos foram ignorados porque estes tipos ainda não são aceitos. Clique em \"Indexar\" para continuar.")]
    public void WhenARunEnds_ThenTheMessageHasItsCounts(bool cancelled, int indexed, int removed, int skipped, int failed,
                                                     int unsupported, Severity severity, string text) {
        // arrange
        var result = new IndexingResult(Guid.NewGuid()) {
            Cancelled = cancelled,
            Indexed = indexed,
            Removed = removed,
            Skipped = skipped,
            Failed = failed,
            Unsupported = unsupported
        };

        // act
        var message = IndexingMessage.Format(result, Localizer);

        // assert
        Assert.Equal(text, message);
        Assert.Equal(severity, IndexingMessage.GetSeverity(result));
    }

    [Theory]
    [InlineData(IndexingError.CollectionNotFound,
                "A coleção não foi encontrada. Ela pode ter sido removida.")]
    [InlineData(IndexingError.FolderUnavailable,
                "Não foi possível abrir a pasta. Verifique se ela existe, se a unidade está conectada e se você tem acesso. Nada foi removido da pesquisa.")]
    [InlineData(IndexingError.Unexpected,
                "A indexação falhou. Tente de novo. Se o erro continuar, feche e abra o InfoPhoenix; os detalhes estão em \"Ver logs da aplicação\" > \"Web\".")]
    public void WhenARunFails_ThenTheMessageIsTheError(IndexingError error, string text) {
        // arrange
        var result = new IndexingResult(Guid.NewGuid()) { Error = error };

        // act
        var message = IndexingMessage.Format(result, Localizer);

        // assert
        Assert.Equal(text, message);
        Assert.Equal(Severity.Error, IndexingMessage.GetSeverity(result));
    }
}