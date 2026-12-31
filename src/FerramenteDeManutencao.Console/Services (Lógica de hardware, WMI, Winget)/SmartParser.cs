using System.Buffers.Binary;

namespace ToolManutencao.Services
{
    public static class SmartParser
    {
        public const byte SetoresRealocados = 0x05;

        private const int TamanhoCabecalho = 2;
        private const int TamanhoAtributo = 12;
        private const int MaximoAtributos = 30;

        /// <summary>
        /// Lê o valor bruto de um atributo S.M.A.R.T. Retorna null se o disco não informa o atributo.
        /// Cada atributo: ID (1 byte), flags (2), valor (1), pior (1), bruto (6), reservado (1).
        /// </summary>
        public static uint? LerValorBruto(byte[] dados, byte idAtributo)
        {
            for (int n = 0; n < MaximoAtributos; n++)
            {
                int i = TamanhoCabecalho + n * TamanhoAtributo;
                if (i + TamanhoAtributo > dados.Length) break;
                if (dados[i] == idAtributo)
                    return BinaryPrimitives.ReadUInt32LittleEndian(dados.AsSpan(i + 5, 4));
            }
            return null;
        }
    }
}
