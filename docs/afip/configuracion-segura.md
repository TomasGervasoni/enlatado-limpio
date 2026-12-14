# Configuración segura de ARCA (ex AFIP)

El certificado y la clave privada no forman parte del repositorio, de `appsettings*.json` ni de imágenes de aplicación. Montá ambos archivos desde un secret manager o un volumen protegido, con permisos de lectura exclusivos para el usuario de la API. No copies claves reales a `.env` versionados.

Configuración soportada por variables de entorno (`__` se convierte en `:`):

- `ARCA__CUIT`: CUIT emisor.
- `ARCA__PUNTOVENTA`: punto de venta habilitado para WSFEv1.
- `ARCA__AMBIENTE`: `Homologacion` o `Produccion`.
- `ARCA__CERTIFICADOPATH`: ruta montada al certificado PEM.
- `ARCA__CLAVEPRIVADAPATH`: ruta montada a la clave privada PEM.
- `ARCA__CLAVEPRIVADAPASSWORD`: opcional, contraseña de clave PEM cifrada; preferí un secret manager.

En desarrollo, usar `dotnet user-secrets` desde el proyecto Api para valores de configuración no incluidos en el repo y rutas a archivos locales protegidos. En producción, inyectar variables/secrets del orquestador y montar el material criptográfico como archivos de solo lectura. No registrar token WSAA, CMS, clave, contraseña ni respuesta SOAP sin sanitizar.

La configuración de esta fase es por proceso. Para SaaS multiempresa hay que guardar los datos no secretos por sucursal y resolver certificados/clave mediante referencias a un secret manager; ver `docs/build/PEDIDOS.md`.

> **Nota**: ARCA (ex AFIP): el dominio del web service sigue siendo afip.gov.ar
