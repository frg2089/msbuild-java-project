# Shimakaze.Java.Sdk

[English](../ReadMe.md)

基于 MSBuild 的 Java 项目（`.javproj`）SDK，支持使用 `dotnet` CLI 完成还原、编译、打包、运行与发布。

## 特性

- 完整支持 `dotnet` CLI 生命周期：`restore`、`build`、`pack`、`publish`、`run`、`clean`、`test`
- 支持 JDK 7–27（`TargetFramework` = `jdk7` .. `jdk27`）
- 自动打包内部类（`*$*.class`）与资源文件（`src\resources`）
- 支持 `MavenPackageReference` 与 `MavenPackageVersion`（通过 `Directory.Packages.props` 集中管理版本），自动读取 `~/.m2/settings.xml`（`<localRepository>`、`<mirrors>`）并递归解析 POM 传递依赖（`<parent>`、`<dependencyManagement>`、`<exclusions>`）
- 支持 `.javproj` 之间的传递性 `ProjectReference`
- 内置常用 JVM 参数属性（`JvmMinHeapSize`、`JvmMaxHeapSize`、`JvmMaxMetaspaceSize`、`JvmGc`、`JvmEncoding`、`JvmEnablePreview`）

## 快速上手

先在本地构建 SDK：

```bash
dotnet build src/Shimakaze.Java.Sdk/Shimakaze.Java.Sdk.msbuildproj --artifacts-path artifacts -c Release
```

然后在 `.javproj` 中引入 `Sdk.props` 与 `Sdk.targets`（可参考 `example/com.example.demo.javproj`）：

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

传参运行：

```bash
dotnet run -- --help
```

## 常用属性

| 属性 | 说明 | 默认值 |
| :--- | :--- | :--- |
| `TargetFramework` | 目标 JDK 版本（`jdk7`–`jdk27`） | 必填 |
| `StartupObject` | 主函数类（用于 `run` 与 JAR `Main-Class`） | - |
| `SourcePath` | Java 源码目录 | `src\java` |
| `ResourcePath` | 资源文件目录 | `src\resources` |
| `DefaultEncoding` | `javac` 源文件编码 | `UTF-8` |
| `JvmEncoding` | `java` 的 `-Dfile.encoding` | `UTF-8` |
| `JvmMinHeapSize` | `-Xms` | - |
| `JvmMaxHeapSize` | `-Xmx` | - |
| `JvmMaxMetaspaceSize` | `-XX:MaxMetaspaceSize` | - |
| `JvmGc` | `-XX:+Use$(JvmGc)GC` | - |
| `JvmEnablePreview` | 为 `True` 时传入 `--enable-preview` | - |
| `EnableDefaultItems` | 是否启用默认 `Compile`/`Resource`/`None` 项 | `True` |
| `AppendTargetFrameworkToOutputPath` | 是否在 `OutputPath` 后附加 `$(TargetFramework)` | `True` |

## 常用项（Item）

- `Compile`：Java 源文件（默认收集 `$(SourcePath)\**\*.java`）
- `Resource`：资源文件（默认收集 `$(ResourcePath)\**\*`，构建时复制到输出目录并打入 JAR）
- `Reference`：本地 `.jar` 引用
- `ProjectReference`：引用其他 `.javproj` 项目（支持传递）
- `MavenPackageReference`：Maven 依赖（`groupId:artifactId`），支持 `Version`、`VersionOverride`、`Repository`（`Central`、`Google` 或自定义 URL）、`AllowInsecureHttp`、`ArtifactFilename`、`Pack`、`Exclusions`
- `MavenPackageVersion`：在 `Directory.Packages.props` 中集中定义 Maven 依赖版本
- `CompileArgs` / `PackArgs` / `JvmArgs`：分别透传给 `javac` / `jar` / `java` 的额外参数
