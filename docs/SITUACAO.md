# Situação do projeto

Atualizado em 01/01/2027, versão 1.0.0. O funcionamento está explicado na [arquitetura](ARQUITETURA.md).

**Resumo:** todas as funções descritas no README estão programadas e o projeto compila. Falta validar em computadores reais e publicar a primeira versão.

## O que foi feito

| Período | Entrega |
|---|---|
| 01 a 12/04/2026 | Menu, leitura de hardware, instalação pelo Winget, otimizações, rede e suporte parcial ao Linux |
| 21/04/2026 | Menus novos, GPU, testes de disco e RAM, ícone e permissão de administrador |
| 31/12/2026 | Correção do S.M.A.R.T., da VRAM e dos tipos de disco; `ProcessRunner` com log; limpeza segura |
| 31/12/2026 | Diagnóstico com 20 verificações e relatório em HTML |
| 31/12/2026 | Perfis de instalação, backup, impressoras, ponto de restauração, modo por comando e publicação por tag |
| 31/12/2026 | Visualização do cache DNS ([PR 1](https://github.com/RaphaelLins6/FerramentaDeCLI/pull/1)) |
| 01/01/2027 | Documentação da arquitetura e da situação do projeto |

## O que foi verificado

- A publicação para Windows e para Linux compila com os comandos do README.
- No Linux, abriram o menu, a leitura de hardware, a ajuda e a versão.
- Em um PC com Windows, segundo a lista de testes: navegação pelos menus em console simulado, diagnóstico e relatório, leitura de hardware e impressoras, teste de porta, cópia de uma pasta, leitura dos perfis e executável por comando.

## O que falta

### Antes de usar em clientes

1. **Fazer os testes manuais.** São 35 no [Testes-Pendentes.pdf](../Testes-Pendentes.pdf), nenhum marcado como concluído. Comece pelos que protegem dados: 13 e 14 (ponto de restauração), 15 (limpeza), 20 a 25 (backup e restauração) e 28 (redefinir a rede).
2. **Testar o cache DNS no Windows**, que ainda não está no PDF: abrir um site, usar **Rede > Ver Cache DNS** e conferir se o endereço aparece. Repetir com o comando `cache-dns` e depois de **Limpar Cache DNS**.
3. **Publicar a primeira versão.** O fluxo de publicação nunca rodou: não há tags nem arquivos em Releases. É o teste 34.

### Correções recomendadas

| Ponto | Consequência |
|---|---|
| O Diagnóstico Completo é aberto fora do `Tela.Menu`, e a leitura final do hardware não trata erros | Em um Windows com WMI corrompido, a ferramenta pode fechar em vez de voltar ao menu |
| Opções desconhecidas são ignoradas no modo por comando | `limpar --simulr`, com erro de digitação, apaga os temporários em vez de simular. Basta ativar a validação estrita do Spectre.Console.Cli |
| A leitura de hardware não usa o limite de 30 segundos do `Wmi` | Um WMI que não responde pode deixar a tela esperando |
| Não há testes automatizados | Uma mudança pode quebrar uma regra sem aviso. As avaliações de disco, espaço, bateria e antivírus já são funções isoladas, fáceis de testar |
| Não há compilação automática nos pull requests | Um erro de compilação só aparece ao compilar à mão ou publicar |
| O executável não é assinado | O SmartScreen do Windows pode mostrar um aviso ao abrir |
| Os logs não são apagados | Acumulam-se aos poucos em `ProgramData` |
| A imagem do README é do menu antigo | Não mostra diagnóstico, impressoras nem backup |

### Adiado

O laudo com orçamento e os testes de bancada ficaram para depois e não bloqueiam a versão atual.
