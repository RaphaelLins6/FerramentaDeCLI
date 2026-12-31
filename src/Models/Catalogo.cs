namespace ToolManutencao.Models
{
    public record Programa(string Nome, string Id);

    public record PerfilInstalacao(string Nome, string? Descricao, List<string> Programas);

    public record Catalogo(List<Programa> Programas, List<PerfilInstalacao> Perfis);
}
