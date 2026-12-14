using Xunit;

namespace Ecommerce.Tests.Reportes;

public class ReportesValidationTests
{
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(0, 100, false)]
    [InlineData(1, 101, false)]
    public void Paginacion_respeta_limites(int page, int size, bool valido) => Assert.Equal(valido, page is >= 1 and <= 1_000_000 && size is >= 1 and <= 100);
}
