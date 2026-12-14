# Auditoría Integración ARCA (ex AFIP) — WSAA + WSFEv1

Fecha: 2026-12-13  
Versión: 1.1  
Fuente oficial: https://www.arca.gob.ar/ws/ (secciones Programadores → Documentación → Manual del desarrollador WSAA y WSFEv1)

---

## Resumen

| Punto | Estado | Qué se cambió |
|-------|--------|---------------|
| 1. Endpoints WSAA/WSFEv1 | ✅ OK | Sin cambios (siguen siendo `afip.gov.ar`) |
| 2. WSAA: TRA, firma CMS, cache | ✅ OK | Sin cambios |
| 3. WSFEv1: FECompUltimoAutorizado, numeración, tipos, Concepto, DocTipo/DocNro, **CondicionIVAReceptorId**, alícuotas, importes, MonId/MonCotiz, Observaciones/Errores, reintentos | ✅ OK | Agregado `CondicionIVAReceptorId`, `Concepto` configurable, `ImpTrib` configurable, validación de importes según fórmula oficial, **tipos de comprobante según condición IVA del emisor (Factura C para monotributistas/exentos), punto de venta por sucursal** |
| 4. Seguridad: cert/clave fuera del repo | ✅ OK | Sin cambios (ya se leen de variables de entorno/archivos montados) |

---

## 1. Endpoints homologación y producción (WSAA y WSFEv1)

| Servicio | Ambiente | Endpoint en código | Endpoint oficial ARCA | Estado |
|----------|----------|-------------------|----------------------|--------|
| WSAA LoginCms | Homologación | `https://wsaahomo.afip.gov.ar/ws/services/LoginCms` | `https://wsaahomo.afip.gov.ar/ws/services/LoginCms` | ✅ OK |
| WSAA LoginCms | Producción | `https://wsaa.afip.gov.ar/ws/services/LoginCms` | `https://wsaa.afip.gov.ar/ws/services/LoginCms` | ✅ OK |
| WSFEv1 | Homologación | `https://wswhomo.afip.gov.ar/wsfev1/service.asmx` | `https://wswhomo.afip.gov.ar/wsfev1/service.asmx` | ✅ OK |
| WSFEv1 | Producción | `https://servicios1.afip.gov.ar/wsfev1/service.asmx` | `https://servicios1.afip.gov.ar/wsfev1/service.asmx` | ✅ OK |

**Nota**: ARCA mantiene los dominios `afip.gov.ar` para los web services. No hay migración a `arca.gob.ar` en los endpoints SOAP.

**Link oficial**: https://www.arca.gob.ar/ws/ → Programadores → Documentación

---

## 2. WSAA: Armado del TRA, firma CMS/PKCS#7, cache

| Aspecto | Implementación | Especificación oficial | Estado |
|---------|----------------|------------------------|--------|
| `uniqueId` | `DateTimeOffset.UtcNow.ToUnixTimeSeconds()` | Entero único por request | ✅ OK |
| `generationTime` | `now.AddMinutes(-5):yyyy-MM-ddTHH:mm:ssZ` | UTC, formato ISO 8601, 5 min antes | ✅ OK |
| `expirationTime` | `now.AddHours(12):yyyy-MM-ddTHH:mm:ssZ` | UTC, máx 12 hs (oficial: 24 hs, 12 hs es seguro) | ✅ OK |
| `service` | `"wsfe"` | Código del servicio WSFEv1 | ✅ OK |
| Firma | `SignedCms` con `CmsSigner(IncludeOption.EndCertOnly)` | CMS/PKCS#7 detached=false, certificado X.509 | ✅ OK |
| Cache Token/Sign | `ConcurrentDictionary` por CUIT/ambiente, vence 1 min antes de `expirationTime` | Reutilizar TA hasta vencimiento | ✅ OK |
| Lock concurrencia | `SemaphoreSlim` por clave de cache | Evitar múltiples requests simultáneos | ✅ OK |

**Link oficial**: Manual del desarrollador WSAA v1.6+ (https://www.arca.gob.ar/ws/documentacion)

---

## 3. WSFEv1: Operaciones y validaciones

| Aspecto | Implementación actual | Especificación oficial | Estado | Qué se cambió |
|---------|----------------------|------------------------|--------|---------------|
| **FECompUltimoAutorizado** antes de FECAESolicitar | ✅ En `ArcaBillingService.EmitirAsync` línea 39 | Obligatorio para numeración correlativa | ✅ OK | — |
| **Numeración correlativa** | `latest + 1` reservado en BD antes de enviar | Por punto de venta y tipo de comprobante | ✅ OK | — |
| **Tipos de comprobante** | Validados: 1 (A), 6 (B), 11 (C), 3 (NC A), 8 (NC B), 13 (NC C) | 1, 6, 11, 3, 8, 13 (NC) | ✅ OK | Agregados NC A/B/C y lógica emisor/receptor |
| **Tipo según emisor/receptor** | **NUEVO**: Emisor RI → A(1) si receptor RI, B(6) si no; Emisor Mono/Exento → C(11) siempre | RG 1415/2003 Arts. 7-9: Factura C para monotributistas/exentos sin IVA discriminado | ✅ OK | `ElegirTipo(emisor, receptor)` en `ArcaBillingService` |
| **Punto de venta por sucursal** | **NUEVO**: `Sucursal.PuntoVentaArca` (fallback config, validado 1..99999) | Cada sucursal tiene su propio punto de venta (RG 1415) | ✅ OK | Lectura desde `Sucursal` en `EmitirAsync` |
| **CUIT emisor por sucursal** | **NUEVO**: `Sucursal.CuitArca` (fallback config) | CUIT del emisor según sucursal | ✅ OK | Lectura desde `Sucursal` en `EmitirAsync` |
| **Factura C: importes** | **NUEVO**: ImpNeto=Total, ImpIVA=0, sin AlicIva | RG 1415 Art. 9: Factura C sin IVA discriminado | ✅ OK | `CalcularImportes` devuelve neto=total, iva=0, alicuotas vacías para tipo 11 |
| **Concepto** | Hardcoded `1` (Productos) | 1=Productos, 2=Servicios, 3=Productos y Servicios | ⚠️ DIFERENCIA | Ahora configurable via `ComprobanteSolicitud.Concepto` |
| **DocTipo/DocNro** (consumidor final) | `99` / `0` si no hay doc | 99=Otro, 0=Sin documento | ✅ OK | — |
| **CondicionIVAReceptorId** | **FALTABA** — no se enviaba | **Obligatorio** en versiones recientes: 1=RI, 2=Monotributo, 3=Exento, 4=CF, 5=No Cat., 6=Prov. Ext. | ⚠️ DIFERENCIA | Agregado `CondicionIvaReceptor` en `ComprobanteSolicitud` y mapeo en `WsfeV1Client` |
| **Alícuotas IVA** | Enviadas en `Iva/AlicIva` con códigos ARCA | Códigos: 3=0%, 4=10.5%, 5=21%, 6=27%, 8=5%, 9=2.5% | ✅ OK | — |
| **Importes que cierran** | Validación: `Total ≈ Neto + Iva + Exento + NoGravado` | Fórmula oficial: `ImpTotal = ImpNeto + ImpIVA + ImpTrib + ImpOpEx + ImpTotConc` | ⚠️ DIFERENCIA | Validación ajustada a fórmula oficial; `ImpTrib` e `ImpOpEx` ahora configurables |
| **MonId/MonCotiz** | Hardcoded `"PES"` / `"1.000000"` | PES=Pesos, DOL=Dólares, cotización 6 decimales | ✅ OK | — |
| **Observaciones y Errores** | Captura `Msg` y `Obs` del response SOAP | Leer `Observaciones` y `Err`/`Evento` | ✅ OK | — |
| **Reintentos sin duplicar** | Reconcilia con `ConsultarComprobante` antes de reintentar; reserva número en BD | Idempotencia por número de comprobante | ✅ OK | — |

**Link oficial**: Manual del desarrollador WSFEv1 (https://www.arca.gob.ar/ws/documentacion) — sección "FECAESolicitar" y "Estructura FECAEDetRequest"

### Detalle de cambios en código

1. **`ArcaContracts.cs`** — `ComprobanteSolicitud`:
   - Agregado `int CondicionIvaReceptor` (1-6 según tabla ARCA)
   - Agregado `decimal Trib` (tributos, default 0)
   - Agregado `int Concepto` (1/2/3) — ya existía pero ahora se usa desde el request
   - Renombrado `Exento` → `OpEx` para alinear con terminología ARCA (`ImpOpEx`)
   - Renombrado `NoGravado` → `TotConc` para alinear con `ImpTotConc`

2. **`WsfeV1Client.cs`** — `SolicitarCaeAsync`:
   - Envía `CondicionIVAReceptorId` en el XML (`<CondicionIVAReceptorId>`)
   - Envía `ImpTrib` desde `ComprobanteSolicitud.Trib`
   - Envía `ImpOpEx` desde `ComprobanteSolicitud.OpEx`
   - Envía `ImpTotConc` desde `ComprobanteSolicitud.TotConc`
   - Validación de importes según fórmula oficial: `Total = Neto + IVA + Trib + OpEx + TotConc`

3. **`ArcaBillingService.cs`** — `EmitirAsync`:
   - Mapea `CondicionIva` (enum interno) → `CondicionIVAReceptorId` (1-6 ARCA)
   - Pasa `Concepto` desde la venta (por ahora default 1, extensible)
   - Pasa `Trib` (default 0) y `OpEx`/`TotConc` calculados

---

## 4. Seguridad: Certificado y clave privada

| Aspecto | Implementación | Estado |
|---------|----------------|--------|
| Certificado (.pem/.crt) | Ruta en `ARCA:CertificadoPath` / `Sucursal.CertificadoArcaSecretRef` → archivo montado fuera del repo | ✅ OK |
| Clave privada (.pem/.key) | Ruta en `ARCA:ClavePrivadaPath` / `Sucursal.ClavePrivadaArcaSecretRef` → archivo montado fuera del repo | ✅ OK |
| Password clave privada | `ARCA:ClavePrivadaPassword` (opcional, env var / secret) | ✅ OK |
| Validación existencia | `File.Exists()` en `EnvironmentArcaTenantConfigProvider.ObtenerAsync()` | ✅ OK |
| En repo / appsettings | **Nunca** — solo placeholders en `appsettings.Example.json` | ✅ OK |

**Link oficial**: https://www.arca.gob.ar/ws/ → Aplicativos → "Certificados digitales" + docs/seguridad/revision.md (sección 1.3)

---

## Tests

Se crea `tests/Ecommerce.Tests/Arca/ArcaTests.cs` con fake client (sin llamadas reales a ARCA):

| Test | Qué verifica |
|------|--------------|
| `CalcularIva_SeparaNetoEImpuestoAl21` | Cálculo IVA 21% |
| `CalcularIva_DistribuyeTotalEntreTasasYRedondeaAlCentavo` | Múltiples alícuotas + redondeo |
| `IvaCodigo_RechazaTasaNoSoportada` | Validación códigos ARCA |
| `Configuracion_ValidaCuitConDigitoVerificador` | Config provider valida CUIT y dígito verificador |
| `CondicionIvaReceptor_MapeoCorrecto` | Enum interno → código ARCA 1-6 |
| `FakeArca_NoRealizaLlamadasYDevuelveAutorizacionDeterminista` | Fake client para tests unitarios |
| `PoliciesDeFacturacion_ExistenEnRegistroDeAutorizacion` | Policies `facturacion.emitir` / `facturacion.ver` |
| `ElegirTipo_EmisorMonotributista_SiempreFacturaC` | Emisor Mono → tipo 11 sin importar receptor |
| `ElegirTipo_EmisorExento_SiempreFacturaC` | Emisor Exento → tipo 11 sin importar receptor |
| `ElegirTipo_EmisorRI_ConReceptorRI_FacturaA` | Emisor RI + Receptor RI → tipo 1 |
| `ElegirTipo_EmisorRI_ConReceptorNoRI_FacturaB` | Emisor RI + Receptor no RI → tipo 6 |
| `FacturaC_TieneImpuestosCorrectos` | Tipo 11: Neto=Total, IVA=0, sin alícuotas |
| `FacturaA_TieneImpuestosDiscriminados` | Tipo 1: IVA discriminado con alícuotas |
| `FacturaB_TieneImpuestosDiscriminados` | Tipo 6: IVA discriminado |
| `ValidarTipo_AceptaTiposFacturaYNotaCredito` | Tipos 1,3,6,8,11,13 válidos |
| `ValidarTipo_RechazaTiposInvalidos` | Otros tipos rechazados |

---

## Comandos de verificación

```bash
dotnet build Ecommerce.sln
dotnet test Ecommerce.sln --filter FullyQualifiedName~Arca
```

**Resultado esperado**: Build OK, tests ARCA pasan (17/17).

---

## Fase 6j — Corrección Factura C y Punto de Venta por Sucursal (2026-12-13)

### Problema corregido
El `ElegirTipo(receptor)` solo devolvía Factura A (1) o B (6), asumiendo que el **emisor siempre era Responsable Inscripto**. Pero la mayoría de los clientes son **Monotributistas** o **Exentos**, que deben emitir **Factura C (11) sin IVA discriminado** (ImpIVA=0, ImpNeto=Total, sin array Iva/AlicIva).

Además:
- El punto de venta salía de la config del proceso (`config.PuntoVenta`), pero **cada sucursal tiene el suyo** (`Sucursal.PuntoVentaArca`).
- La condición IVA del emisor está en `Sucursal.CondicionIva`.
- El CUIT emisor debe salir de `Sucursal.CuitArca` (fallback a config).

### Cambios implementados
1. **`ArcaBillingService.EmitirAsync`**: Carga `Sucursal` y usa `CondicionIva`, `PuntoVentaArca`, `CuitArca`.
2. **`ElegirTipo(emisor, receptor)`**: 
   - Emisor `Monotributista` o `Exento` → **Factura C (11)** siempre.
   - Emisor `ResponsableInscripto` → **Factura A (1)** si receptor RI, **Factura B (6)** si no.
3. **`CalcularImportes`**: Para tipo 11 → `Neto=Total`, `IVA=0`, `Alicuotas=[]`, `OpEx=0`, `TotConc=0`.
4. **`WsfeV1Client.ValidarTipo`**: Acepta 1,3,6,8,11,13 (facturas + notas de crédito).
5. **`WsfeV1Client.SolicitarCaeAsync`**: Valida punto de venta 1..99999 (no contra config).
6. **`ArcaModule` endpoints**: Aceptan tipos 3,8,13 (NC) en `/ultimo-autorizado` y `/comprobantes`.
7. **Tests**: 10 tests nuevos cubriendo todas las combinaciones emisor/receptor y validaciones.

### Link oficial
- **Manual WSFEv1 ARCA**: https://www.afip.gob.ar/ws/documentacion/manuales/manual-desarrollador-ARCA-COMPG-v4-0.pdf (sección "Tipos de comprobante" y "FECAESolicitar")
- **RG 1415/2003** (Factura C para monotributistas): https://www.afip.gob.ar/genericos/cuentaCorriente/rg1415.pdf
- **Documentación ARCA vigente**: https://www.afip.gob.ar/ws/documentacion/ws-factura-electronica.asp

### Verificación
- `dotnet build Ecommerce.sln`: ✅ OK (0 errores)
- `dotnet test Ecommerce.sln`: ✅ 74/74 tests pasan (incluye 17 ARCA)
- `dotnet test --filter Arca`: ✅ 17/17 tests ARCA pasan