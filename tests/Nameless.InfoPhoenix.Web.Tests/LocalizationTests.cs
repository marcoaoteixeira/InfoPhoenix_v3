using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MudBlazor;

namespace Nameless.InfoPhoenix.Web;

public class LocalizationTests(InfoPhoenixWebFactory factory) : IClassFixture<InfoPhoenixWebFactory> {
    private static readonly CultureInfo PtBr = new("pt-BR");

    [Fact]
    public void WhenResolvingRequestLocalizationOptions_ThenOnlyPtBrIsAllowed() {
        // arrange & act
        var options = factory.Services.GetRequiredService<IOptions<RequestLocalizationOptions>>().Value;

        // assert
        Assert.Equal(PtBr, options.DefaultRequestCulture.Culture);
        Assert.Equal(PtBr, options.DefaultRequestCulture.UICulture);
        Assert.Equal([PtBr], options.SupportedCultures);
        Assert.Equal([PtBr], options.SupportedUICultures);
    }

    [Fact]
    public void WhenUsingPtBrUiCulture_ThenMudBlazorBuiltInTextIsTranslated() {
        // arrange
        var previous = CultureInfo.CurrentUICulture;
        using var scope = factory.Services.CreateScope();
        var interceptor = scope.ServiceProvider.GetRequiredService<ILocalizationInterceptor>();

        try {
            // act
            CultureInfo.CurrentUICulture = new CultureInfo("en-US");
            var english = interceptor.Handle("MudDataGrid_Apply").Value;
            CultureInfo.CurrentUICulture = PtBr;
            var portuguese = interceptor.Handle("MudDataGrid_Apply").Value;

            // assert
            Assert.NotEqual(english, portuguese);
        } finally {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
