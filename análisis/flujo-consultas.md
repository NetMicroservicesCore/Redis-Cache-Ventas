# Flujo de consultas: endpoint, Redis y SQL Server

Documento basado en la implementación actual. No contiene credenciales ni datos de ventas reales.

## Diagrama Archify

Abrir [HTML interactivo](endpoint-redis.html) localmente para seleccionar nodos y
consultar explicaciones y enlaces al código. [SVG](endpoint-redis.svg) ofrece una
vista estática y [JSON](endpoint-redis.workflow.json) contiene la fuente editable.

![Flujo de consultas](endpoint-redis.svg)

Generado con [Archify](https://archify.si/) 3.3.4, sin instalación global. Las
referencias están fijadas al commit `047b5ee53fbb7a0801d335aa7adf6c51c43d0833`;
los cambios de esta entrega añaden documentación, no alteran el comportamiento.
El diagrama representa control lógico, no tiempos ni una traza medida.
Los nodos de lectura y escritura agrupan adaptador, proveedor y servidor; sus
explicaciones identifican cada participante. La selección por DI se representa
en el flujo, aunque sucede al resolver las dependencias de la petición.

Para regenerar desde la raíz con una copia de Archify, sustituir RUTA_ARCHIFY:

```powershell
node RUTA_ARCHIFY/bin/archify.mjs finalize workflow "análisis/endpoint-redis.workflow.json" "análisis/endpoint-redis.html" --repo-root . --quality showcase --out-dir "análisis/revision-2" --json
node RUTA_ARCHIFY/bin/export-svg.mjs "análisis/endpoint-redis.html" "análisis/endpoint-redis-v2.svg" light
```

Usar una carpeta de revisión nueva en posteriores generaciones y un SVG nuevo
para conservar la evidencia anterior. Actualizar la revisión y las citas si cambia
la lógica. Los archivos delivery, finalize y browser-check son comprobantes de
Archify; no sustituyen las pruebas funcionales de la API.

## Participantes

| Elemento | Responsabilidad |
|---|---|
| Cliente / Swagger | Envía GET individual o paginado y recibe JSON o ProblemDetails. |
| Program / DependencyInjection | Configura opciones y selecciona SQL directo o el decorador Redis al resolver el servicio. |
| VentasController | Recibe parámetros y cancelación; convierte venta ausente en 404 y resultados en 200. |
| IVentaService / VentaService | Valida paginación y delega sin conocer infraestructura. |
| IVentaRepository | Contrato común implementado por SQL y el decorador. |
| CachedVentaRepository | Decide entre caché y SQL; verifica identidad de venta y metadatos de página. |
| VentaCacheKeys | Construye claves con GUID e IdPos o página y tamaño. |
| RedisJsonCache | Serializa/deserializa JSON UTF-8 y trata fallos esperados de Redis. |
| IDistributedCache / RedisCache | Proveedor Microsoft.Extensions.Caching.StackExchangeRedis; transporte mediante StackExchange.Redis. |
| Servidor Redis | Almacena entradas temporales con expiración absoluta. Es un proceso externo. |
| VentaRepository | Ejecuta las consultas EF Core sin seguimiento y proyecta DTO. |
| PosCajaDbContext / VentaConfiguration | Mapean dbo.venta y la clave compuesta, con tipos y precisiones SQL. |
| SQL Server | Fuente persistente de ventas; no se modifica el esquema en el flujo. |
| ApiExceptionHandler / ProblemDetails | Convierte paginación inválida a 400 y fallos no tratados a 500 seguro. |

## Arranque y selección de implementación

1. El host enlaza secciones SqlServer y Redis a opciones tipadas. Los validadores
   comprueban valores, no la disponibilidad de los servidores.
2. AddPosCajaSqlServer registra DbContext y VentaRepository por solicitud. El
   repositorio también queda disponible con la clave de servicio `sql`.
3. AddPosCajaRedis registra el proveedor IDistributedCache. Su registro no inicia
   un servidor Redis ni abre por sí solo una conexión.
4. AddCachedVentaRepository reemplaza el registro sin clave de IVentaRepository.
   Con Enabled=false devuelve el repositorio SQL sin resolver RedisJsonCache;
   con Enabled=true construye CachedVentaRepository alrededor del repositorio `sql`.
5. VentaService, los repositorios y DbContext tienen alcance Scoped. RedisJsonCache
   y el proveedor de caché se comparten; no almacenan datos de petición en campos.

## Venta individual

`GET /api/ventas/{idVenta:guid}/{idPos:int}` requiere ambos componentes de la clave.
El controlador delega y pasa CancellationToken hasta las operaciones de datos.

Con Redis habilitado, la clave es `{prefix}item:{idVenta:N}:{idPos}`. El formato N
usa minúsculas sin guiones. TryGetAsync puede devolver Found=false por ausencia,
expiración, error Redis, JSON inválido o JSON null. Un Found=true solo confirma
deserialización; el decorador también compara IdVenta e IdPos.

Un acierto válido vuelve al controlador sin consultar SQL ni renovar el TTL.
En ausencia o entrada rechazada, VentaRepository ejecuta Where por ambas claves,
Select al DTO y SingleOrDefaultAsync con AsNoTracking. Si no existe, se devuelve
404 sin almacenar el null. Si existe, se intenta guardar y se devuelve 200.

## Página

`GET /api/ventas?pagina=1&tamanoPagina=50` valida página mínima 1, tamaño 1–100 y
desplazamiento compatible con Int32 antes de tocar el repositorio. Los errores de
conversión de parámetros HTTP también pueden producir 400 mediante ApiController.

La clave es `{prefix}page:{pagina}:size:{tamanoPagina}`. Además de deserializar,
se comprueba que página y tamaño coincidan, Items no sea null, la cantidad no
supere el tamaño y TotalRegistros no sea negativo. No es una auditoría completa
del contenido ni una comparación con SQL en cada acierto.

Si hace falta SQL, se ejecutan LongCountAsync y una consulta OrderBy(IdVenta),
ThenBy(IdPos), Skip y Take con proyección. No se carga toda la tabla para paginar.
Las dos consultas no garantizan una instantánea única frente a cambios concurrentes.
Una página vacía es válida, se guarda y devuelve 200 con Items vacío.

## Fallos, expiración y límites

- RedisException y RedisTimeoutException se tratan como caché no disponible.
  Un fallo esperado de escritura no descarta el resultado ya obtenido de SQL.
- JsonException de lectura produce ausencia; de escritura omite el guardado.
  No se absorben indiscriminadamente todas las excepciones.
- SQL y errores inesperados se propagan al manejador HTTP; no se inventan resultados vacíos.
- La cancelación se propaga y no se transforma en un acierto ni un fallo tolerado
  de Redis. No se garantiza una respuesta HTTP si el cliente ya se desconectó.
- El TTL absoluto predeterminado es 60 segundos y es configurable. Una lectura
  no lo renueva. No hay invalidación automática por cambios en SQL.
- No se cachean respuestas HTTP completas: se almacenan DTO y páginas.
- Una página no crea entradas individuales. Tampoco hay exclusión mutua entre
  fallos simultáneos de caché: varias peticiones pueden consultar SQL a la vez.
- Un log de lectura JSON satisfactoria precede a la validación del decorador;
  una entrada con identidad incorrecta todavía puede provocar consulta SQL.

## Cómo verificar el recorrido

Usar el perfil https-redis-local para WSL local. Consultar una página o una venta
existente, comprobar EXISTS y TTL con la clave exacta, repetir antes de expirar y
revisar los logs. HTTP 200 solo no demuestra un acierto de Redis. Para el historial
de resultados y la prueba de fallo en el puerto 6399, consultar [README](../README.md).

## Mapa del código

- [Host](../Api.Redis/Program.cs) y [controlador](../Api.Redis/Controllers/VentasController.cs).
- [Servicio](../PosCaja.Application/VentaService.cs) y [contrato](../PosCaja.Application/IVentaRepository.cs).
- [Decorador](../PosCaja.Infrastructure.Redis/CachedVentaRepository.cs),
  [JSON](../PosCaja.Infrastructure.Redis/RedisJsonCache.cs) y [claves](../PosCaja.Infrastructure.Redis/VentaCacheKeys.cs).
- [Repositorio SQL](../PosCaja.Infrastructure.SqlServer/VentaRepository.cs) y
  [mapeo](../PosCaja.Infrastructure.SqlServer/VentaConfiguration.cs).
- [Errores HTTP](../Api.Redis/ApiExceptionHandler.cs).

Los comentarios XML del código describen responsabilidades y contratos. Los
tipos y precisiones de todas las propiedades de Venta/DTO se definen explícitamente
en VentaConfiguration; no se generan migraciones a partir de esta documentación.

## Mapa de pruebas

| Archivos en PosCaja.Tests | Responsabilidad |
|---|---|
| VentaServiceTests, VentasApiTests | Validación, clave compuesta, códigos HTTP y documentación. |
| SqlMappingTests, SqlServerOptionsTests | Metadatos EF, tipos y configuración SQL. |
| RedisCacheSettingsTests, RedisCacheSettingsValidatorTests, RedisStartupTests | Opciones, validación y arranque sin conexiones innecesarias. |
| VentaCacheKeysTests | Separación de claves y formato estable. |
| RedisJsonCacheTests, RedisJsonCacheWriteTests | JSON, expiración configurada, cancelación y fallos tolerados. |
| CachedVentaRepositoryTests | Aciertos, ausencia, entradas incorrectas y consulta SQL. |
| RedisDependencyInjectionTests | Composición, Redis deshabilitado y alcance de servicios. |

Las pruebas automatizadas usan sustitutos de servicios externos; la evidencia
de integración real se registra separadamente en README.
