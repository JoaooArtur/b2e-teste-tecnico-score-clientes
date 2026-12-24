using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace ClienteScore.Application.Clientes;

internal static class CursorDeListagem
{
    private static readonly UTF8Encoding Utf8Estrito = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Gerar(PosicaoNaListagem posicao) =>
        Base64Url.EncodeToString(Utf8Estrito.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{posicao.Id}|{posicao.Nome}")));

    // O cursor vem da URL: \0, por exemplo, passaria daqui e viraria um erro do banco.
    public static PosicaoNaListagem? Ler(string cursor)
    {
        try
        {
            var partes = Utf8Estrito.GetString(Base64Url.DecodeFromChars(cursor)).Split('|', 2);
            return partes.Length == 2 && long.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && !partes[1].Any(char.IsControl)
                ? new PosicaoNaListagem(partes[1], id)
                : null;
        }
        catch (Exception ex) when (ex is FormatException or DecoderFallbackException)
        {
            return null;
        }
    }
}
