using OB2CaptchaOcrPlugin.Inference;
using Xunit;

namespace OB2CaptchaOcrPlugin.Tests.Inference;

public class ToandevCaptchaOcrTests
{
    [Theory]
    [InlineData("001.gif", "uauwu", 0)]
    [InlineData("001.gif", "uauwu", 5)]
    [InlineData("002.jpg", "731", 3)]
    [InlineData("003.jpg", "44u69", 0)]
    [InlineData("004.jpg", "BVeTU2", 0)]
    [InlineData("005.jpg", "WJEDK", 0)]
    [InlineData("006.jpg", "QQTX", 0)]
    [InlineData("007.jpg", "ND8A3U", 0)]
    [InlineData("008.jpg", "cabchow", 0)]
    [InlineData("009.jpg", "159708", 0)]
    [InlineData("010.jpg", "6894", 4)]
    [InlineData("011.jpg", "9nKwz", 0)]
    [InlineData("012.jpg", "UMZXM", 0)]
    [InlineData("013.jpg", "8M68", 0)]
    public void Solve_ReadsKnownCaptchas(string fileName, string expected, int expectedLength)
    {
        EnsureModelExists();
        var base64 = ReadExampleAsBase64(fileName);

        var solution = ToandevCaptchaOcr.Solve(base64, expectedLength);

        Assert.Equal(expected, solution);
    }

    [Fact]
    public async Task Solve_SupportsConcurrentCalls()
    {
        EnsureModelExists();
        var base64 = ReadExampleAsBase64("001.gif");

        var solutions = await Task.WhenAll(
            Enumerable.Range(0, 32)
                .Select(_ => Task.Run(() => ToandevCaptchaOcr.Solve(base64))));

        Assert.All(solutions, solution => Assert.Equal("uauwu", solution));
    }

    private static void EnsureModelExists()
    {
        var modelPath = Path.Combine(AppContext.BaseDirectory, "Models", "Toandev", "model.onnx");

        if (!File.Exists(modelPath))
        {
            Assert.Skip("Place model.onnx under OB2CaptchaOcrPlugin\\Models\\Toandev to run this integration test.");
        }
    }

    private static string ReadExampleAsBase64(string fileName)
    {
        var imagePath = Path.Combine(AppContext.BaseDirectory, "Examples", fileName);
        return Convert.ToBase64String(File.ReadAllBytes(imagePath));
    }
}
