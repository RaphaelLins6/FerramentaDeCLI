# <img src="src/infraestrutura-de-ti.ico" width="40" height="40" /> FERRAMENTA DE MANUTENÇÃO DE TI

## 📝 Descrição
Ferramenta de linha de comando (CLI) desenvolvida em **.NET** para suporte técnico em Windows: diagnóstico com relatório, instalação de programas, rede, manutenção, impressoras e backup.

![Screenshot do Menu Principal](Assets/TelaDaFerramenta.png)

*Imagem de uma versão anterior; o menu atual tem mais opções.*

## 📚 Documentação
* [Arquitetura](docs/ARQUITETURA.md): como roda, o que cada serviço faz e por quê.
* [Situação do projeto](docs/SITUACAO.md): o que está pronto e o que falta.
* [Testes pendentes](Testes-Pendentes.pdf): roteiro dos testes manuais.

---

## ✨ Funcionalidades Principais
* **Diagnóstico Completo:** Verifica discos, memória, estabilidade, segurança, sistema, rede e bateria em um clique, sem alterar nada.
* **Relatório em HTML:** Resumo com cliente, técnico, problemas encontrados e recomendações, salvo em `Documentos\Relatorios de TI` e pronto para imprimir.
* **Hardware:** SO, CPU, RAM, discos e GPU, com setores realocados, temperatura e horas de uso dos discos.
* **Programas:** Instalação silenciosa por perfil ou por escolha, e atualização de tudo pelo Winget.
* **Rede:** Ping, rota, roteador, portas, DNS, endereços guardados no cache DNS, renovação de IP e redefinição da rede.
* **Manutenção:** Limpeza com prévia, reparo com DISM e SFC, ponto de restauração, plano de energia e status da licença.
* **Impressoras:** Lista, limpeza da fila e reinício do serviço de impressão.
* **Backup:** Arquivos do usuário, drivers e redes Wi-Fi, com restauração de drivers e redes.
* **Registro em Log:** Cada comando executado fica em `C:\ProgramData\FerramentaDeManutencao\Logs`, com resultado e código de saída.

---

## ⌨️ Uso por Comando
Sem argumentos, a ferramenta abre o menu. Com argumentos, executa e sai, o que serve para scripts e tarefas agendadas. Use um terminal **aberto como administrador**; em um terminal comum, o Windows abre outra janela, que se fecha ao terminar.

| Comando | O que faz |
|---|---|
| `diagnostico --relatorio --cliente "Maria"` | Diagnóstico com relatório (`--saida` escolhe a pasta) |
| `hardware` | Informações do hardware |
| `cache-dns` | Mostra os endereços guardados no cache DNS |
| `perfis` | Lista os perfis de instalação |
| `instalar --perfil escritorio` | Instala os programas do perfil |
| `atualizar` | Atualiza todos os programas, sem perguntar |
| `limpar --simular` | Mostra o que seria apagado; sem `--simular`, apaga sem perguntar |
| `ponto-restauracao` | Cria um ponto de restauração |
| `backup-drivers E:\Backup` | Exporta os drivers instalados |
| `--help` ou `--version` | Mostra a ajuda ou a versão; `<comando> --help` mostra as opções do comando |

Códigos de saída: `0` sucesso, `1` falha, `2` diagnóstico com problema crítico.

## 📦 Perfis de Instalação
Edite o `perfis.json` que fica ao lado do executável para mudar os programas e perfis. O `id` é o do Winget (`winget search nome`). Sem o arquivo, a ferramenta usa a lista padrão.

---

## 🛠️ Tecnologias e Ferramentas

![.NET](https://img.shields.io/badge/.NET-512BD4?style=flat-square&logo=dotnet&logoColor=white) ![Gemini](https://img.shields.io/badge/AI--Assisted-Gemini-12B5DE?style=flat-square&logo=google-gemini&logoColor=white)

* **Linguagem:** C# (.NET 10)
* **Interface:** Spectre.Console (Rich CLI)
* **Consultas:** WMI (Windows Management Instrumentation)
* **Desenvolvimento Assistido:** Google Gemini (Otimização de algoritmos e UX/UI).

---

## 📂 Estrutura do Projeto
```
FerramentaDeCLI/
├── .github/workflows/release.yml   # Publica o executável no GitHub Releases
├── docs/                           # Arquitetura e situação do projeto
├── src/
│   ├── Commands/                   # Menus e telas
│   │   └── Cli/                    # Modo por comando
│   ├── Models/                     # Estruturas de dados
│   ├── Services/                   # Lógica: hardware, Winget, rede, backup, log
│   ├── Program.cs                  # Ponto de entrada
│   ├── Servicos.cs                 # Monta os serviços
│   └── perfis.json                 # Programas e perfis de instalação
└── Testes-Pendentes.pdf            # Testes manuais que faltam
```

---

## ⚙️ Requisitos
* **Windows 10/11.** No Linux funcionam apenas as informações de hardware, a rede e a limpeza do APT.
* **Permissões de Administrador.**
* **.NET SDK 10.0+**, só para compilar.

## 🚀 Como Compilar e Rodar
1 - Certifique-se de ter o SDK do .NET instalado.

2 - Abra o terminal na pasta raiz do projeto.

3 - Para rodar diretamente:

```
Start-Process dotnet -ArgumentList "run --project src/FerramentaDeManutencao.csproj" -Verb RunAs
```

4 - Para gerar o executável final para o Windows:

```
dotnet publish src/FerramentaDeManutencao.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:PublishTrimmed=false /p:IncludeNativeLibrariesForSelfExtract=true
```

5 - Para gerar o executável final para o Linux:
```
dotnet publish src/FerramentaDeManutencao.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true
```

6 - Para publicar uma versão no GitHub Releases, envie uma tag:
```
git tag v1.0.0
git push origin v1.0.0
```
