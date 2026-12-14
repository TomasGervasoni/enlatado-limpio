namespace Ecommerce.Api.Common;

public interface IEndpointModule
{
    static abstract void Map(IEndpointRouteBuilder app);
}
