using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ToolManutencao.Models;

namespace ToolManutencao.Services
{
    /// <summary>
    /// Lê os programas e perfis de instalação. Usa o perfis.json ao lado do executável, que pode ser editado,
    /// ou a cópia embutida quando o arquivo não existe.
    /// </summary>
    public class CatalogoService
    {
        private static readonly JsonSerializerOptions Opcoes = new()
        {
            PropertyNameCaseInsensitive = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        };

        private readonly string _caminho;

        public CatalogoService(string? caminho = null) => _caminho = caminho ?? Path.Combine(AppContext.BaseDirectory, "perfis.json");

        /// <exception cref="InvalidDataException">O arquivo existe, mas tem conteúdo inválido.</exception>
        public Catalogo Carregar()
        {
            try
            {
                var catalogo = JsonSerializer.Deserialize<Catalogo>(LerTexto(), Opcoes)
                    ?? throw new InvalidDataException("o arquivo está vazio");
                Validar(catalogo);
                return catalogo;
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException($"Erro em {_caminho}: {ex.Message}", ex);
            }
        }

        public static PerfilInstalacao? Procurar(Catalogo catalogo, string nome) =>
            catalogo.Perfis.FirstOrDefault(p => string.Compare(p.Nome, nome, CultureInfo.InvariantCulture,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0);

        public static List<Programa> ProgramasDoPerfil(Catalogo catalogo, PerfilInstalacao perfil) =>
            catalogo.Programas.Where(p => perfil.Programas.Contains(p.Id, StringComparer.OrdinalIgnoreCase)).ToList();

        private string LerTexto()
        {
            if (File.Exists(_caminho)) return File.ReadAllText(_caminho);
            using var recurso = typeof(CatalogoService).Assembly.GetManifestResourceStream("perfis.json")
                ?? throw new InvalidDataException("lista padrão não encontrada");
            using var leitor = new StreamReader(recurso);
            return leitor.ReadToEnd();
        }

        private static void Validar(Catalogo catalogo)
        {
            if (catalogo.Programas is null || catalogo.Perfis is null)
                throw new InvalidDataException("faltam as listas \"programas\" e \"perfis\"");

            foreach (var programa in catalogo.Programas)
            {
                if (string.IsNullOrWhiteSpace(programa.Nome)) throw new InvalidDataException("há um programa sem nome");
                // O ID vira argumento do winget: não pode começar com "-" nem ter espaços
                if (!Regex.IsMatch(programa.Id ?? "", @"^[\w][\w.+\-]*$"))
                    throw new InvalidDataException($"ID inválido em \"{programa.Nome}\"");
            }

            var ids = catalogo.Programas.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var perfil in catalogo.Perfis)
            {
                if (string.IsNullOrWhiteSpace(perfil.Nome) || perfil.Programas is null)
                    throw new InvalidDataException("há um perfil sem nome ou sem programas");
                var ausente = perfil.Programas.FirstOrDefault(id => !ids.Contains(id));
                if (ausente != null) throw new InvalidDataException($"o perfil \"{perfil.Nome}\" usa \"{ausente}\", que não está em \"programas\"");
            }
        }
    }
}
