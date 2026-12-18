using System.Reflection;

// 4.28 (pedido de 18/12: "quero passar a fazer tudo pelo Claude Code"): a versão gravada no .exe sai do Program.Version.
// No Windows, o build.cmd usa o csc do .NET Framework, que monta a informação de versão do .exe a partir destes atributos
// (o atualizador lê o FILEVERSION). No Linux, o build.sh copia o mesmo número para o res/app.rc antes do windres.
[assembly: AssemblyTitle("Nvs Hunting")]
[assembly: AssemblyDescription("Nvs Hunting")]
[assembly: AssemblyProduct("Nvs Hunting")]
[assembly: AssemblyVersion(NvsHunting.Program.Version + ".0.0")]
[assembly: AssemblyFileVersion(NvsHunting.Program.Version + ".0.0")]
[assembly: AssemblyInformationalVersion(NvsHunting.Program.Version + ".0")]
