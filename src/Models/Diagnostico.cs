namespace ToolManutencao.Models
{
    public enum Nivel { Ok, Informativo, Indisponivel, Atencao, Critico }

    public record ItemDiagnostico(string Categoria, string Nome, Nivel Nivel, string Valor, string? Recomendacao = null);

    public record DiscoInfo(string Modelo, string Tipo, string Tamanho, string Status, int? SaudeWindows, uint? SetoresRealocados,
        int? Temperatura = null, long? HorasDeUso = null);

    public record DadosAtendimento(string Cliente, string Tecnico, string Servicos);

    public record RelatorioDiagnostico(
        DateTime Data,
        string Computador,
        string Modelo,
        string NumeroSerie,
        IReadOnlyList<(string Componente, string Detalhes)> Hardware,
        IReadOnlyList<ItemDiagnostico> Itens)
    {
        public int Contar(Nivel nivel) => Itens.Count(i => i.Nivel == nivel);
    }
}
