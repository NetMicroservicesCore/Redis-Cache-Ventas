using System.Globalization;

namespace PosCaja.Infrastructure.Redis
{
    /// <summary>Construye claves estables independientes de la cultura; el prefijo debe terminar en dos puntos.</summary>
    public static class VentaCacheKeys
    {
        /// <summary>Incluye item, GUID en formato N (sin guiones) e IdPos para preservar la clave compuesta.</summary>
        public static string ForVenta(string prefix,Guid idVenta,int idPos)
        {
            var ventaId = idVenta.ToString("N");
            var posId = idPos.ToString(CultureInfo.InvariantCulture);
            return $"{prefix}item:{ventaId}:{posId}";
        }

        /// <summary>Incluye página y tamaño; una página no genera entradas individuales de ventas.</summary>
        public static string ForPage(string prefix,int pagina,int tamanoPagina)
        {
            var page = pagina.ToString(CultureInfo.InvariantCulture);
            var size = tamanoPagina.ToString(CultureInfo.InvariantCulture);
            return $"{prefix}page:{page}:size:{size}";
        }
    }
}
