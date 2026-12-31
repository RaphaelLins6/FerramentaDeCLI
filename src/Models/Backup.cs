namespace ToolManutencao.Models
{
    /// <param name="Carregado">Falso quando o usuário não está conectado e o registro dele não pode ser lido.</param>
    public record PerfilUsuario(string Nome, string Caminho, string Sid, bool Carregado);

    public record PastaUsuario(string Nome, string Caminho);
}
