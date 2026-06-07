using Microsoft.ML.OnnxRuntime;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace OB2CaptchaOcrPlugin.Inference;

internal static class ToandevCaptchaOcr
{
    private const int InputHeight = 32;
    private const int InputWidth = 128;
    private const int InputChannels = 3;
    private const string ModelFileName = "model.onnx";
    private const string Vocab = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ!\\\"#$%&'()*+,-./:;<=>?@[\\\\]^_`{|}~";
    private static readonly object ResolverLock = new();

    // Loading an ONNX model is relatively expensive, so keep one session alive and reuse it for all captchas.
    private static readonly Lazy<InferenceSession> Session = new(CreateSession);
    private static bool resolverRegistered;

    public static string Solve(string base64, int expectedLength = 0)
    {
        if (expectedLength < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedLength));
        }

        var input = Preprocess(base64);
        var session = Session.Value;
        var inputName = session.InputMetadata.Keys.First();
        using var inputTensor = OrtValue.CreateTensorValueFromMemory(
            input,
            [1, InputChannels, InputHeight, InputWidth]);
        using var runOptions = new RunOptions();
        var inputs = new Dictionary<string, OrtValue>
        {
            [inputName] = inputTensor
        };

        using var outputs = session.Run(runOptions, inputs, session.OutputNames);
        var logits = outputs[0].GetTensorDataAsSpan<float>();
        var dimensions = outputs[0].GetTensorTypeAndShape().Shape;

        if (dimensions.Length != 3)
        {
            throw new InvalidOperationException(
                $"Unexpected Toandev OCR output rank {dimensions.Length}; expected rank 3");
        }

        var sequenceLength = checked((int)dimensions[1]);
        var classCount = checked((int)dimensions[2]);
        return Decode(logits, sequenceLength, classCount, expectedLength);
    }

    private static InferenceSession CreateSession()
    {
        RegisterNativeResolver();
        var modelPath = ResolveModelPath();
        return new InferenceSession(modelPath);
    }

    private static void RegisterNativeResolver()
    {
        lock (ResolverLock)
        {
            if (resolverRegistered)
            {
                return;
            }

            try
            {
                // OB2 loads plugins dynamically, so the normal app .deps.json native probing does not know
                // about this plugin's runtimes folder. This resolver points ONNX Runtime to the packaged
                // native binary for the current OS and CPU architecture.
                NativeLibrary.SetDllImportResolver(typeof(InferenceSession).Assembly, ResolveNativeLibrary);
            }
            catch (InvalidOperationException)
            {
                // Another resolver is already registered. Fall back to the default native probing behavior.
            }

            resolverRegistered = true;
        }
    }

    private static IntPtr ResolveNativeLibrary(
        string libraryName,
        Assembly assembly,
        DllImportSearchPath? searchPath)
    {
        if (!IsOnnxRuntimeNativeLibrary(libraryName))
        {
            return IntPtr.Zero;
        }

        foreach (var candidate in GetNativeLibraryCandidates(libraryName))
        {
            if (NativeLibrary.TryLoad(candidate, out var handle))
            {
                return handle;
            }
        }

        return IntPtr.Zero;
    }

    private static bool IsOnnxRuntimeNativeLibrary(string libraryName)
    {
        var baseName = Path.GetFileNameWithoutExtension(libraryName);

        return baseName.StartsWith("onnxruntime", StringComparison.OrdinalIgnoreCase)
               || baseName.StartsWith("libonnxruntime", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> GetNativeLibraryCandidates(string libraryName)
    {
        var assemblyFolder = GetAssemblyFolder();
        var runtimeId = GetCurrentRuntimeIdentifier();

        foreach (var fileName in GetNativeLibraryFileNames(libraryName))
        {
            yield return Path.Combine(assemblyFolder, fileName);
            yield return Path.Combine(assemblyFolder, "runtimes", runtimeId, "native", fileName);
        }
    }

    private static IEnumerable<string> GetNativeLibraryFileNames(string libraryName)
    {
        var fileName = Path.GetFileName(libraryName);

        if (Path.HasExtension(fileName))
        {
            yield return fileName;
        }

        var baseName = Path.GetFileNameWithoutExtension(fileName);

        if (OperatingSystem.IsWindows())
        {
            yield return $"{baseName}.dll";
        }
        else if (OperatingSystem.IsLinux())
        {
            yield return baseName.StartsWith("lib", StringComparison.Ordinal)
                ? $"{baseName}.so"
                : $"lib{baseName}.so";
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return baseName.StartsWith("lib", StringComparison.Ordinal)
                ? $"{baseName}.dylib"
                : $"lib{baseName}.dylib";
        }
    }

    private static string GetCurrentRuntimeIdentifier()
    {
        var os = OperatingSystem.IsWindows()
            ? "win"
            : OperatingSystem.IsLinux()
                ? "linux"
                : OperatingSystem.IsMacOS()
                    ? "osx"
                    : throw new PlatformNotSupportedException("This OCR plugin supports Windows, Linux and macOS");

        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            Architecture.Arm => "arm",
            _ => throw new PlatformNotSupportedException(
                $"Unsupported process architecture: {RuntimeInformation.ProcessArchitecture}")
        };

        return $"{os}-{arch}";
    }

    private static string ResolveModelPath()
    {
        var assemblyFolder = GetAssemblyFolder();
        var candidates = new[]
        {
            Path.Combine(assemblyFolder, ModelFileName),
            Path.Combine(assemblyFolder, "Models", "Toandev", ModelFileName)
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            $"Could not find {ModelFileName}. Place it next to OB2CaptchaOcrPlugin.dll or under Models\\Toandev.");
    }

    private static string GetAssemblyFolder()
        => Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;

    private static float[] Preprocess(string base64)
    {
        var bytes = Convert.FromBase64String(StripDataUriPrefix(base64));
        using var image = Image.Load<Rgba32>(bytes);

        // Match the Python torchvision pipeline used by the model author:
        // RGB image -> bicubic resize to 128x32 -> float tensor in NCHW layout -> normalize to [-1, 1].
        image.Mutate(static ctx => ctx.Resize(new ResizeOptions
        {
            Size = new Size(InputWidth, InputHeight),
            Mode = ResizeMode.Stretch,
            Sampler = KnownResamplers.Bicubic
        }));

        var pixels = new Rgba32[InputWidth * InputHeight];
        image.CopyPixelDataTo(pixels);

        var tensor = new float[InputChannels * InputHeight * InputWidth];
        var channelSize = InputHeight * InputWidth;

        for (var y = 0; y < InputHeight; y++)
        {
            for (var x = 0; x < InputWidth; x++)
            {
                var pixelIndex = (y * InputWidth) + x;
                var pixel = pixels[pixelIndex];

                tensor[pixelIndex] = Normalize(pixel.R);
                tensor[channelSize + pixelIndex] = Normalize(pixel.G);
                tensor[(2 * channelSize) + pixelIndex] = Normalize(pixel.B);
            }
        }

        return tensor;
    }

    private static string StripDataUriPrefix(string base64)
    {
        var commaIndex = base64.IndexOf(',', StringComparison.Ordinal);
        return commaIndex >= 0 ? base64[(commaIndex + 1)..] : base64;
    }

    private static float Normalize(byte value) => ((value / 255f) - 0.5f) / 0.5f;

    private static string Decode(
        ReadOnlySpan<float> logits,
        int sequenceLength,
        int classCount,
        int expectedLength)
    {
        if (expectedLength > 0)
        {
            return DecodeCtcWithExpectedLength(logits, sequenceLength, classCount, expectedLength);
        }

        var result = new char[sequenceLength];
        var resultLength = 0;

        // The model emits one class distribution per sequence timestep.
        // Class 0 is EOS (end of string); classes 1..N map to the vocabulary above.
        for (var step = 0; step < sequenceLength; step++)
        {
            var offset = step * classCount;
            var bestClass = ArgMax(logits[offset..(offset + classCount)]);

            if (bestClass == 0)
            {
                break;
            }

            var vocabIndex = bestClass - 1;

            if (vocabIndex < 0 || vocabIndex >= Vocab.Length)
            {
                continue;
            }

            result[resultLength++] = Vocab[vocabIndex];
        }

        return new string(result, 0, resultLength);
    }

    private static string DecodeCtcWithExpectedLength(
        ReadOnlySpan<float> logits,
        int sequenceLength,
        int classCount,
        int expectedLength)
    {
        const int beamWidth = 50;
        var activeSequenceLength = GetActiveSequenceLength(logits, sequenceLength, classCount);
        var beams = new Dictionary<string, BeamScore>
        {
            [string.Empty] = new(0f, float.NegativeInfinity)
        };
        var logProbabilities = new float[classCount];

        // CTC emits many timesteps for a short string. Prefix beam search combines paths that
        // differ only by repeated characters or blank timesteps, while enforcing the known length.
        for (var step = 0; step < activeSequenceLength; step++)
        {
            var offset = step * classCount;
            LogSoftmax(logits[offset..(offset + classCount)], logProbabilities);
            var nextBeams = new Dictionary<string, BeamScore>();

            foreach (var (prefix, score) in beams)
            {
                var totalScore = LogSumExp(score.Blank, score.NonBlank);
                UpdateBlank(nextBeams, prefix, totalScore + logProbabilities[0]);

                for (var classIndex = 1; classIndex < classCount; classIndex++)
                {
                    var vocabIndex = classIndex - 1;

                    if (vocabIndex >= Vocab.Length)
                    {
                        continue;
                    }

                    var character = Vocab[vocabIndex];
                    var characterScore = logProbabilities[classIndex];
                    var repeatedCharacter = prefix.Length > 0 && prefix[^1] == character;

                    if (repeatedCharacter)
                    {
                        UpdateNonBlank(nextBeams, prefix, score.NonBlank + characterScore);
                    }

                    if (prefix.Length >= expectedLength)
                    {
                        continue;
                    }

                    var extendedPrefix = prefix + character;
                    var extensionScore = repeatedCharacter
                        ? score.Blank + characterScore
                        : totalScore + characterScore;
                    UpdateNonBlank(nextBeams, extendedPrefix, extensionScore);
                }
            }

            beams = nextBeams
                .OrderByDescending(pair => LogSumExp(pair.Value.Blank, pair.Value.NonBlank))
                .Take(beamWidth)
                .ToDictionary();
        }

        var bestMatch = beams
            .Where(pair => pair.Key.Length == expectedLength)
            .OrderByDescending(pair => LogSumExp(pair.Value.Blank, pair.Value.NonBlank))
            .Select(pair => pair.Key)
            .FirstOrDefault();

        if (bestMatch is null)
        {
            throw new InvalidOperationException(
                $"The OCR model could not produce a solution with exactly {expectedLength} characters");
        }

        return bestMatch;
    }

    private static int GetActiveSequenceLength(
        ReadOnlySpan<float> logits,
        int sequenceLength,
        int classCount)
    {
        for (var step = 0; step < sequenceLength; step++)
        {
            var offset = step * classCount;

            if (ArgMax(logits[offset..(offset + classCount)]) == 0)
            {
                return step;
            }
        }

        return sequenceLength;
    }

    private static void LogSoftmax(ReadOnlySpan<float> logits, Span<float> output)
    {
        var max = logits[0];

        for (var i = 1; i < logits.Length; i++)
        {
            max = Math.Max(max, logits[i]);
        }

        var sum = 0d;

        for (var i = 0; i < logits.Length; i++)
        {
            sum += Math.Exp(logits[i] - max);
        }

        var logSum = max + Math.Log(sum);

        for (var i = 0; i < logits.Length; i++)
        {
            output[i] = (float)(logits[i] - logSum);
        }
    }

    private static void UpdateBlank(Dictionary<string, BeamScore> beams, string prefix, float score)
    {
        if (!beams.TryGetValue(prefix, out var current))
        {
            current = new(float.NegativeInfinity, float.NegativeInfinity);
        }

        beams[prefix] = current with { Blank = LogSumExp(current.Blank, score) };
    }

    private static void UpdateNonBlank(Dictionary<string, BeamScore> beams, string prefix, float score)
    {
        if (!beams.TryGetValue(prefix, out var current))
        {
            current = new(float.NegativeInfinity, float.NegativeInfinity);
        }

        beams[prefix] = current with { NonBlank = LogSumExp(current.NonBlank, score) };
    }

    private static float LogSumExp(float left, float right)
    {
        if (float.IsNegativeInfinity(left))
        {
            return right;
        }

        if (float.IsNegativeInfinity(right))
        {
            return left;
        }

        var max = Math.Max(left, right);
        return max + MathF.Log(MathF.Exp(left - max) + MathF.Exp(right - max));
    }

    private static int ArgMax(ReadOnlySpan<float> values)
    {
        var bestIndex = 0;
        var bestValue = values[0];

        for (var i = 1; i < values.Length; i++)
        {
            if (values[i] <= bestValue)
            {
                continue;
            }

            bestValue = values[i];
            bestIndex = i;
        }

        return bestIndex;
    }

    private readonly record struct BeamScore(
        float Blank = float.NegativeInfinity,
        float NonBlank = float.NegativeInfinity);
}
