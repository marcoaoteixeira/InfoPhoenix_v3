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

    [Theory]
    [InlineData(1, null, Severity.Success, "1 documento recriado na pasta.")]
    [InlineData(3, null, Severity.Success, "3 documentos recriados na pasta.")]
    [InlineData(0, RecreationError.CollectionNotFound, Severity.Error,
                "A coleção não foi encontrada. Ela pode ter sido removida.")]
    [InlineData(0, RecreationError.NotIndexed, Severity.Error,
                "Há documentos sem cópia no banco de dados, ou a coleção ainda não foi indexada. Clique em \"Indexar\" primeiro. Nada foi excluído.")]
    [InlineData(0, RecreationError.FolderUnavailable, Severity.Error,
                "Não foi possível abrir ou criar a pasta. Verifique se a unidade está conectada e se você tem acesso. Nada foi excluído.")]
    [InlineData(0, RecreationError.Outdated, Severity.Error,
                "A pasta ou a coleção mudou depois da confirmação. Nada foi excluído. Tente de novo.")]
    [InlineData(0, RecreationError.CopyUnusable, Severity.Error,
                "A cópia de “um.txt” no banco de dados não pode ser usada. Nada foi excluído.")]
    [InlineData(0, RecreationError.NotWritten, Severity.Error,
                "Não foi possível gravar “um.txt” na pasta. Verifique se há espaço no disco e se você tem permissão. Nada foi excluído.")]
    [InlineData(0, RecreationError.FileInUse, Severity.Error,
                "Não foi possível usar “um.txt”. Se ele estiver aberto em outro programa, feche-o e tente de novo. Nada foi excluído.")]
    [InlineData(0, RecreationError.Unfinished, Severity.Error,
                "A recriação parou em “um.txt” e pode haver documentos faltando na pasta. As cópias continuam no banco de dados. Feche o arquivo, se estiver aberto, e clique em \"Recriar documentos\" de novo antes de indexar.")]
    [InlineData(3, RecreationError.NotDeleted, Severity.Error,
                "Os documentos foram recriados, mas não foi possível excluir “um.txt”, que não tem cópia no banco de dados. Clique em \"Recriar documentos\" de novo ou exclua o arquivo você mesmo.")]
    [InlineData(3, RecreationError.DeletedForGood, Severity.Error,
                "Os documentos foram recriados, mas o Windows excluiu “um.txt” para sempre, e não há cópia dele no banco de dados. Para guardar uma cópia dos outros arquivos, clique em \"Indexar\".")]
    [InlineData(0, RecreationError.Unexpected, Severity.Error,
                "A recriação dos documentos falhou. As cópias continuam no banco de dados. Tente de novo; os detalhes estão em \"Ver logs da aplicação\" > \"Web\".")]
    public void WhenARecreationEnds_ThenTheMessageSaysHow(int recreated, RecreationError? error, Severity severity, string text) {
        // arrange
        var result = new IndexingResult(Guid.NewGuid()) {
            Recreation = new RecreationResult(recreated) { Error = error, FileName = "um.txt" }
        };

        // act
        var message = IndexingMessage.Format(result, Localizer);

        // assert
        Assert.Equal(text, message);
        Assert.Equal(severity, IndexingMessage.GetSeverity(result));
    }
}