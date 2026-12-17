# Shimakaze.Java.Sdk

[简体中文](.github/ReadMe.zh-Hans.md)

An MSBuild SDK for building, packing, running, and publishing Java projects (`.javproj`) using the `dotnet` CLI.

## Features

- Full `dotnet` CLI lifecycle: `restore`, `build`, `pack`, `publish`, `run`, `clean`, `test`
- JDK 7–27 target support (`TargetFramework` = `jdk7` .. `jdk27`)
- Automatic inner class (`*$*.class`) and resource (`src\resources`) packaging
- `MavenPackageReference` & `MavenPackageVersion` (Central Package Management via `Directory.Packages.props`), reading `~/.m2/settings.xml` (`<localRepository>`, `<mirrors>`) and resolving transitive POM dependencies (`<parent>`, `<dependencyManagement>`, `<exclusions>`)
- Transitive `ProjectReference` support between `.javproj` projects
- Built-in JVM property helpers (`JvmMinHeapSize`, `JvmMaxHeapSize`, `JvmMaxMetaspaceSize`, `JvmGc`, `JvmEncoding`, `JvmEnablePreview`)

## Quick Start

Build the SDK locally first:

```bash
dotnet build src/Shimakaze.Java.Sdk/Shimakaze.Java.Sdk.msbuildproj --artifacts-path artifacts -c Release
```

Then import `Sdk.props` and `Sdk.targets` in your `.javproj` (see `example/com.example.demo.javproj`):

```xml
<Project>
  <Import Project="..\artifacts\bin\Shimakaze.Java.Sdk\release\Sdk\Sdk.props" />

  <PropertyGroup>
    <TargetFramework>jdk11</TargetFramework>
    <StartupObject>com.example.demo.Demo</StartupObject>
  </PropertyGroup>

  <ItemGroup>
    <MavenPackageReference Include="org.slf4j:slf4j-simple" Version="2.0.13" />
  </ItemGroup>

  <Import Project="..\artifacts\bin\Shimakaze.Java.Sdk\release\Sdk\Sdk.targets" />
</Project>
```

Run with arguments:

```bash
dotnet run -- --help
```

## Common Properties

| Property | Description | Default |
| :--- | :--- | :--- |
| `TargetFramework` | Target JDK version (`jdk7`–`jdk27`) | Required |
| `StartupObject` | Main class for `run` and JAR `Main-Class` | - |
| `SourcePath` | Java source directory | `src\java` |
| `ResourcePath` | Resource files directory | `src\resources` |
| `DefaultEncoding` | Source file encoding for `javac` | `UTF-8` |
| `JvmEncoding` | `-Dfile.encoding` for `java` | `UTF-8` |
| `JvmMinHeapSize` | `-Xms` | - |
| `JvmMaxHeapSize` | `-Xmx` | - |
| `JvmMaxMetaspaceSize` | `-XX:MaxMetaspaceSize` | - |
| `JvmGc` | `-XX:+Use$(JvmGc)GC` | - |
| `JvmEnablePreview` | Pass `--enable-preview` when `True` | - |
| `EnableDefaultItems` | Enable default `Compile`/`Resource`/`None` items | `True` |
| `AppendTargetFrameworkToOutputPath` | Append `$(TargetFramework)` to `OutputPath` | `True` |

## Common Items

- `Compile`: Java source files (auto-included from `$(SourcePath)\**\*.java`)
- `Resource`: Resource files (auto-included from `$(ResourcePath)\**\*`, copied to output & packed into JAR)
- `Reference`: Local `.jar` files
- `ProjectReference`: Other `.javproj` projects (transitive)
- `MavenPackageReference`: Maven artifacts (`groupId:artifactId`), supports `Version`, `VersionOverride`, `Repository` (`Central`, `Google`, or URL), `AllowInsecureHttp`, `ArtifactFilename`, `Pack`, `Exclusions`
- `MavenPackageVersion`: Central version definitions in `Directory.Packages.props`
- `CompileArgs` / `PackArgs` / `JvmArgs`: Extra arguments passed to `javac` / `jar` / `java`
