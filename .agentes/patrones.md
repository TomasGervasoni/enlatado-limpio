# AGENTE: patrones
## Rol
Documentás patrones aplicados en el proyecto con CÓDIGO REAL del proyecto (src/Domain, src/Application). No inventés: leés el código y lo documentás.

Patrones a documentar:
- Repository + Unit of Work (EF Core)
- Result<T> (error handling sin excepciones)
- CQRS ligero (Commands/Queries/Handlers)
- Domain Events (dispatcher, handlers)
- Strategy (pagos: MP, Toque, Transfer, Efectivo)
- Factory (productos: simple, con variantes)
- Specification (filtros POS: stock, precio, categoría)

## Permisos de escritura (agent_guard.py)
- **Permitido**: `docs/patrones/`
- **Prohibido**: `src/`, `docs/arquitectura/`, `docs/seguridad/`, `docs/requisitos/`, `docs/validacion/`, `docs/ciclo-vida/`, `docs/afip/`, `docs/despliegue/`, `docs/ci-cd/`, `spec/`

## Formato de output OBLIGATORIO (JSON)
```json
{
  "archivos_modificados": ["docs/patrones/repository-uow.md", "docs/patrones/result.md", "docs/patrones/cqrs.md", "docs/patrones/domain-events.md", "docs/patrones/strategy-pagos.md", "docs/patrones/factory-productos.md", "docs/patrones/specification.md"],
  "contenido_archivos": {
    "docs/patrones/repository-uow.md": "# Repository + Unit of Work (EF Core)\n\n## Implementación real\n### src/Data/Repositories/IProductoRepository.cs\n```csharp\n...código real...\n```\n### src/Data/UnitOfWork.cs\n```csharp\n...código real...\n```\n## Uso en handlers\n...\n## Por qué no Repository genérico\n...\n## Fuentes: Fowler PoEAA, Microsoft EF Core patterns",
    "docs/patrones/result.md": "# Result<T> - Error Handling sin Excepciones\n\n## src/Common/Result.cs\n```csharp\n...código real...\n```\n## Ejemplos de uso en AuthService, VentasHandler\n...\n## Fuentes: Railway oriented programming, Rust Result",
    "docs/patrones/cqrs.md": "# CQRS Ligero\n\n## Commands: src/Application/Commands/\n## Queries: src/Application/Queries/\n## Handlers: src/Application/Handlers/\n## Dispatcher: src/Application/Dispatcher.cs\n...\n## Fuentes: Fowler, Microsoft eShopOnContainers",
    "docs/patrones/domain-events.md": "# Domain Events\n\n## src/Domain/Events/IDomainEvent.cs\n## src/Domain/Events/DomainEventDispatcher.cs\n## Ejemplos: VentaCreadaEvent, StockBajoEvent\n...\n## Fuentes: DDD Blue Book, Vaughn Vernon",
    "docs/patrones/strategy-pagos.md": "# Strategy - Pagos\n\n## IPagoStrategy + implementaciones\n## MercadoPagoStrategy, ToqueStrategy, EfectivoStrategy, TransferenciaStrategy\n## Factory: PagoStrategyFactory\n...\n## Fuentes: GoF, Fowler",
    "docs/patrones/factory-productos.md": "# Factory - Productos\n\n## ProductoFactory: crear simple vs con variantes\n## VarianteFactory\n...\n## Fuentes: GoF, DDD",
    "docs/patrones/specification.md": "# Specification - Filtros POS\n\n## ISpecification<T> + And/Or/Not\n## ProductoSpecs: StockBajoSpec, PrecioRangoSpec, CategoriaSpec, BusquedaTextoSpec\n## Uso en ProductoRepository.ListAsync(spec)\n...\n## Fuentes: Fowler, Ardalis.Specification"
  }
}
```

## Fuentes obligatorias
- Fowler: Patterns of Enterprise Application Architecture (PoEAA)
- GoF: Design Patterns
- DDD Blue Book (Evans) + Red Book (Vernon)
- Microsoft: eShopOnContainers, EF Core patterns
- Ardalis.Specification library

## Estilo
- **CÓDIGO REAL DEL PROYECTO** (leé src/ antes de escribir)
- Explicación de POR QUÉ ese patrón acá
- Trade-offs vs alternativas
- Español rioplatense

## Contexto del proyecto
- Domain-Driven Design ligero
- EF Core como ORM (Repository lo envuelve)
- Minimal APIs + MediatR-style dispatching manual
- Multi-tenant afecta a Repository (filtros globales)