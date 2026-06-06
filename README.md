# OB2CaptchaOcrPlugin
Captcha OCR plugin for OpenBullet 2.

This plugin targets `.NET 10` and supports two development workflows for `RuriLib`:

## 1. Develop against the OpenBullet2 source tree
If you clone this repository next to the main `OpenBullet2` repository, the plugin automatically uses a project reference to `..\OpenBullet2\RuriLib\RuriLib.csproj`.

This is the best workflow for contributors who are actively working on both repositories because:
- you compile against the current source
- you get source navigation and debugging
- you avoid manually copying SDK files around

## 2. Develop against a local SDK folder
If you do not want to clone the full `OpenBullet2` repository, place `RuriLib.dll` in `sdk\RuriLib.dll`, or set the `OpenBullet2PluginSdkDir` MSBuild property to a folder that contains it.

Example:

```powershell
dotnet build -p:OpenBullet2PluginSdkDir=C:\path\to\ob2-plugin-sdk
```

The plugin marks `RuriLib` as `Private=false`, so it is used for compilation but is not copied to the plugin output. That avoids shipping a duplicate copy of a core OpenBullet 2 assembly with the plugin.

## Documentation
For user-facing plugin and external library documentation, see the docs site:
- https://docs.openbullet.dev/docs/plugins/general-info
- https://docs.openbullet.dev/docs/lolicode/external-libraries

## Packaging
Download `model.onnx` from https://huggingface.co/toandev/OCR-for-Captcha and place it at:

```powershell
OB2CaptchaOcrPlugin\Models\Toandev\model.onnx
```

Then run:

```powershell
dotnet msbuild OB2CaptchaOcrPlugin\OB2CaptchaOcrPlugin.csproj -t:PackagePlugin -p:Configuration=Release
```

The package folder will be created at:

```powershell
artifacts\OB2CaptchaOcrPlugin
```

You can override the model path if needed:

```powershell
dotnet msbuild OB2CaptchaOcrPlugin\OB2CaptchaOcrPlugin.csproj -t:PackagePlugin -p:ToandevModelPath=C:\path\to\model.onnx
```

The package includes ONNX Runtime native assets under the `runtimes` folder for Windows x64/arm64,
Linux x64/arm64 and macOS arm64.
