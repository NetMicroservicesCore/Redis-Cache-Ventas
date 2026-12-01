# Redis-Cache-Ventas

API del punto de venta para consultar la tabla venta con caché Redis.

## Implementación — fases 1–5

API REST de solo lectura sobre la tabla existente `pos_caja.dbo.venta`, con .NET 10, Entity Framework Core y Redis. Alcance local implementado y validado; no incluye autenticación ni despliegue de producción.

## Capas

El [análisis del flujo](análisis/flujo-consultas.md) explica los participantes,
decisiones y errores. Incluye el [diagrama Archify interactivo](análisis/endpoint-redis.html)
y su [fuente editable](análisis/endpoint-redis.workflow.json). Para interactuar,
descargar el HTML y abrirlo en el navegador; GitHub muestra el archivo fuente.

![Flujo de endpoints, Redis y SQL Server](análisis/endpoint-redis.svg)

Un acierto válido evita SQL. Una ausencia o fallo esperado de Redis recurre a SQL;
una venta inexistente devuelve 404 y una página vacía devuelve 200. Los detalles
de los participantes se pueden explorar en el HTML.

- **PosCaja.Domain**: entidad Venta, sin dependencias externas.
- **PosCaja.Application**: DTO, contratos IVentaRepository/IVentaService, VentaService y validación.
- **PosCaja.Infrastructure.SqlServer**: DbContext, configuración de tabla y VentaRepository.
- **PosCaja.Infrastructure.Redis**: configuración tipada, claves, RedisJsonCache y CachedVentaRepository mediante IDistributedCache.
- **Api.Redis**: HTTP, OpenAPI, ProblemDetails y composición de dependencias.
- **PosCaja.Tests**: pruebas del servicio, metadatos EF y API mediante servidor de pruebas y repositorio simulado.

Flujo: `VentasController → VentaService → CachedVentaRepository → Redis`; ante ausencia de datos o fallos de caché, consulta `VentaRepository → SQL Server` y trata de guardar el resultado. Con Redis deshabilitado utiliza directamente el repositorio SQL.

Las bibliotecas se pueden referenciar desde otro host .NET 10. Para registrar el acceso a datos se utiliza `services.AddPosCajaSqlServer(options => configuration.GetSection(SqlServerOptions.SectionName).Bind(options))`; el host registra `IVentaService, VentaService` con alcance Scoped. La API carga la configuración y la biblioteca recibe opciones tipadas, sin leer archivos ni variables de entorno directamente y sin depender de HttpContext.

## Fase 1: configurar la conexión

Requisitos: SDK .NET 10 y acceso a SQL Server con permiso SELECT sobre dbo.venta. Ejecutar desde la carpeta de la solución:

```powershell
dotnet restore Api.Redis.slnx
dotnet user-secrets set "SqlServer:Server" "SERVIDOR\INSTANCIA" --project Api.Redis
dotnet user-secrets set "SqlServer:Database" "pos_caja" --project Api.Redis
dotnet user-secrets set "SqlServer:IntegratedSecurity" "true" --project Api.Redis
```

Sustituir servidor e instancia. La autenticación integrada utiliza la identidad del proceso y requiere que el sistema esté configurado para admitirla. Para autenticación SQL, establecer `SqlServer:IntegratedSecurity=false` y proporcionar `SqlServer:User` y `SqlServer:Password` en User Secrets. Si se cambia a autenticación integrada, eliminar ambas propiedades de credenciales. User Secrets es almacenamiento de desarrollo y no cifra los valores.

El certificado SQL debe ser válido para el servidor indicado; si el servidor local usa un certificado autofirmado, configurar su confianza o usar TrustServerCertificate=True exclusivamente para ese entorno de desarrollo.

Los perfiles locales `http` y `https` de launchSettings.json establecen `SqlServer__TrustServerCertificate=true` para trabajar con la instancia local de desarrollo. Esta variable del perfil tiene prioridad sobre el valor heredado de Windows. El cifrado permanece habilitado por defecto. No utilizar estos perfiles para conectar a producción: omiten la validación de identidad del servidor.

Se verificó que la instancia local presentaba un timeout SSL de pre-login con validación del certificado, mientras que con esta excepción podía abrir la conexión y consultar dbo.venta. Esto no justifica desactivar Encrypt ni ampliar los tiempos de espera.

En producción, ejecutar la aplicación publicada sin perfiles de lanzamiento y mantener `SqlServer__Encrypt=true` y `SqlServer__TrustServerCertificate=false`, con un certificado válido y confiable en SQL Server. Reiniciar Visual Studio después de modificar las variables de Windows para que herede sus nuevos valores.

### Configuración centralizada y producción

`SqlServerOptions` centraliza las propiedades y construye la cadena mediante `SqlConnectionStringBuilder`, que preserva contraseñas con caracteres especiales. `SqlServerOptionsValidator` valida al iniciar, incluso antes de la primera consulta, sin incluir los valores en sus mensajes de error. Nunca registrar las opciones completas ni la cadena generada.

| Variable de entorno | Predeterminado | Uso |
|---|---|---|
| `SqlServer__Server` | Sin valor | Obligatorio; servidor, instancia o host y puerto como `sql.example.com,1433`. |
| `SqlServer__Database` | Sin valor | Obligatorio; `pos_caja`. |
| `SqlServer__IntegratedSecurity` | `false` | `true` para autenticación integrada, `false` para usuario y contraseña SQL. |
| `SqlServer__User` | Sin valor | Obligatorio para autenticación SQL; omitir con autenticación integrada. |
| `SqlServer__Password` | Sin valor | Obligatorio para autenticación SQL; omitir con autenticación integrada. |
| `SqlServer__Encrypt` | `true` | Cifrar la conexión. |
| `SqlServer__TrustServerCertificate` | `false` | Validar el certificado del servidor. |

El proveedor estándar de .NET convierte `__` en `:`. Las variables de entorno tienen prioridad sobre appsettings y User Secrets; los argumentos de línea de comandos tienen prioridad sobre las variables de entorno. No pasar contraseñas como argumentos de ejecución.

Ejemplo de variables no secretas en PowerShell para un proceso de producción:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:SqlServer__Server = "sql.example.com,1433"
$env:SqlServer__Database = "pos_caja"
$env:SqlServer__IntegratedSecurity = "false"
$env:SqlServer__Encrypt = "true"
$env:SqlServer__TrustServerCertificate = "false"
```

Inyectar `SqlServer__User` y `SqlServer__Password` mediante el mecanismo de secretos del servicio, contenedor u orquestador. Las variables deben estar disponibles para el proceso que hospeda la API. Las opciones se leen al iniciar: reiniciar la aplicación después de cambiar sus valores.

La validación comprueba la configuración obligatoria, no la conectividad ni la validez de las credenciales en SQL Server. Un inicio correcto no sustituye la prueba de conexión.

**Migración:** `ConnectionStrings:PosCaja` y `ConnectionStrings__PosCaja` ya no se utilizan. Reemplazarlas por las propiedades anteriores y retirar los valores antiguos del entorno o User Secrets. No se migran secretos automáticamente.

No se ejecutan migraciones, EnsureCreated, Migrate ni el script CREATE TABLE. Las claves foráneas se representan como valores escalares; no se consultan las tablas relacionadas.

## Fase 2: comportamiento de consultas

La clave de venta es compuesta: IdVenta (Guid) e IdPos (int). Los importes conservan la precisión del script y Supervisor permite null. FechaVenta se devuelve sin asignar zona horaria.

Las lecturas usan AsNoTracking y proyección a DTO. El listado se ordena por id_venta y después id_pos y pagina dentro de SQL Server. El total utiliza LongCountAsync. El conteo y la página son consultas separadas: modificaciones concurrentes pueden hacer que reflejen instantes distintos. La paginación por desplazamiento también puede cambiar entre peticiones si se insertan o eliminan ventas.

## Fase 3: ejecutar y consultar

```powershell
dotnet build Api.Redis.slnx
dotnet test Api.Redis.slnx
dotnet run --project Api.Redis --launch-profile https
```

API: https://localhost:7096. Si el certificado HTTPS local no es de confianza, ejecutar `dotnet dev-certs https --trust`.

- `GET /api/ventas/{idVenta}/{idPos}`: 200 o 404.
- `GET /api/ventas?pagina=1&tamanoPagina=50`: página con items, pagina, tamanoPagina y totalRegistros.
- `GET /openapi/v1.json`: documento OpenAPI en Development.
- `GET /swagger`: documentación interactiva Swagger UI en Development.

Para explorar la API, abrir https://localhost:7096/swagger después de iniciar el perfil https. Expandir una operación y usar **Try it out**, completar los parámetros y pulsar **Execute**. Las consultas se ejecutan contra el SQL Server configurado; requieren una conexión válida y permisos de lectura.

Swagger UI utiliza el documento generado por Microsoft.AspNetCore.OpenApi, sin un segundo generador de esquemas. Incluye descripciones de las operaciones, parámetros, modelos y respuestas. Tanto Swagger UI como el documento OpenAPI están deshabilitados en Production.

El archivo Api.Redis/Api.Redis.http incluye ejemplos. Sustituir los identificadores del ejemplo por claves reales.

Página mínima: 1. Tamaño: 1 a 100, predeterminado 50. La paginación inválida o un desplazamiento superior a Int32.MaxValue devuelve 400. Una página vacía devuelve 200 e items vacío. Los errores internos devuelven ProblemDetails genérico y un traceId; no se convierten en páginas vacías.

Las pruebas automatizadas no requieren SQL Server ni Redis. Comprueban validación, claves, cancelación, HTTP, serialización, metadatos de mapeo y protección de errores. **No sustituyen una prueba contra SQL Server real.**

Para validar la integración real, configurar la conexión y comprobar:

1. Consultar una clave existente y comparar todas sus columnas, importes y nulls con SQL.
2. Consultar una clave inexistente y verificar 404; verificar ambos IdPos si existen ventas con el mismo IdVenta.
3. Recorrer páginas sobre datos sin cambios concurrentes; comparar orden, cantidad y total con SQL.
4. Consultar una página fuera del total y verificar items vacío.

El Dockerfile incluye las bibliotecas necesarias para compilar la API. El despliegue y la ejecución en contenedor no forman parte de estas fases.

## Redis local en Ubuntu/WSL

La integración de Redis ya está implementada. Para probarla desde Visual Studio,
seleccionar el perfil **https-redis-local**. Desde PowerShell:

```powershell
dotnet run --project Api.Redis --launch-profile https-redis-local
```

Este perfil usa localhost:6379, base 0, sin TLS ni autenticación, prefijo
`poscaja:pruebas:` y expiración absoluta de 60 segundos. Es exclusivo para la
instancia local de desarrollo; sobrescribe las variables Redis del proceso.
Para otro servidor, usar los perfiles habituales y variables `Redis__*`.
Las variables `$env:` de una terminal no se transfieren a Visual Studio.

Al iniciar, la API informa si la caché está habilitada. Eso no verifica la conexión.
El perfil local también muestra lecturas y escrituras de caché en el log Debug.
Un HTTP 200 no demuestra un acierto: ante fallos de Redis se consulta SQL.

Después de consultar `/api/ventas?pagina=1&tamanoPagina=50`, ejecutar dentro de
`redis-cli`, antes de 60 segundos:

```text
SELECT 0
EXISTS poscaja:pruebas:page:1:size:50
TTL poscaja:pruebas:page:1:size:50
```

Se espera EXISTS=1 y TTL positivo. Una segunda petición debe registrar
«Lectura de caché satisfactoria». Sin nuevas peticiones, al expirar TTL devuelve -2.
Si la compilación informa archivos bloqueados por Api.Redis, detener la depuración
antes de recompilar; no es un error de Redis.

## Fase 4: comportamiento de caché

PosCaja.Infrastructure.Redis contiene CachedVentaRepository e IDistributedCache,
expiración absoluta de 60 segundos y retorno a SQL ante fallos de Redis.

El registro se realiza en este orden: `AddPosCajaSqlServer`, `AddPosCajaRedis`,
`AddCachedVentaRepository`. El repositorio SQL se resuelve con la clave de servicio
`sql`; el decorador y el servicio de consultas tienen alcance por solicitud.
Redis está deshabilitado por defecto. Se configura con `Redis__Enabled`, `Host`,
`Port`, `Database`, `KeyPrefix`, `TtlSeconds`, `Ssl`, `SslHost`, `User`, `Password`,
`ConnectTimeoutMilliseconds` y `AsyncTimeoutMilliseconds`, todos con prefijo `Redis__`.
Esta versión admite base 0. No guardar credenciales en archivos versionados.

| Consulta | Formato de clave con el prefijo local |
|---|---|
| Venta | `poscaja:pruebas:item:{idVenta:N}:{idPos}` |
| Página | `poscaja:pruebas:page:{pagina}:size:{tamanoPagina}` |

El GUID usa minúsculas sin guiones (`N`). El tamaño de página no es el TTL.
Una página no genera claves individuales para sus ventas. Las ventas inexistentes
no se almacenan; las páginas vacías sí. Las lecturas no renuevan la expiración.
No hay invalidación automática cuando SQL cambia: los datos pueden permanecer
desactualizados hasta que expire la entrada.

## Fase 5: cierre y evidencia de validación local

Cierre documentado el 1 de diciembre de 2026. Suite automatizada: 165 pruebas
aprobadas, sin fallos. Cubre configuración, arranque, claves, lectura/escritura,
decorador, composición de dependencias, HTTP y mapeo SQL, sin servicios externos.

Las siguientes verificaciones se realizaron con SQL Server y Redis en Ubuntu/WSL;
las pruebas manuales adicionales fueron confirmadas por el usuario:

| Verificación | Evidencia observada |
|---|---|
| Conectividad | Redis respondió `PONG`. |
| Página inicial | HTTP 200, `EXISTS=1`, TTL de 60 y escritura satisfactoria. |
| Acierto de página | Segunda consulta con lectura de caché satisfactoria. |
| Expiración | Se observó una clave ausente (`TTL=-2`) y recreación posterior con TTL positivo; no se midió el instante exacto de expiración. |
| Redis inaccesible | API dirigida al puerto 6399: RedisConnectionException, consulta SQL y HTTP 200. No se detuvo Redis. |
| Restauración | Al regresar al perfil local se creó de nuevo la página, con TTL 51. |
| Venta individual | TTL 49; una escritura y dos lecturas satisfactorias para VentaDto. |
| Aislamiento de páginas | Claves (1,50), (2,50) y (1,60) coexistieron con TTL 41, 51 y 42; el usuario confirmó completar las comprobaciones de lectura. |

Para reproducir la prueba individual, consultar primero un ID existente en Swagger.
En Redis CLI usar `TTL poscaja:pruebas:item:GUID_SIN_GUIONES:ID_POS`, sustituyendo
los marcadores. Repetir el endpoint antes de que expire y comprobar el mensaje
`Lectura de caché satisfactoria para VentaDto`.

Para reproducir el fallo de conexión, detener la API y ejecutar:

```powershell
dotnet run --project Api.Redis --launch-profile https-redis-local -- --Redis:Port=6399
```

Verificar antes que 6399 no aloje Redis. Consultar en Swagger y comprobar HTTP 200
desde SQL y avisos de fallo de caché. Detener esa ejecución y volver al perfil local
sin el argumento. Esta prueba verifica conexión fallida y recuperación tras reiniciar;
no certifica recuperación automática de una conexión durante una caída en producción.

El aislamiento entre ventas con igual GUID y distintos IdPos se cubre mediante
pruebas automatizadas; no se documenta una comprobación real de ese caso.
No se realizaron pruebas de carga, despliegue ni una auditoría exhaustiva de datos SQL.

La API actual es para desarrollo local, sin autenticación. No se debe publicar como servicio compartido sin completar esa etapa.
