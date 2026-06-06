using OB2CaptchaOcrPlugin.Inference;
using Xunit;

namespace OB2CaptchaOcrPlugin.Tests.Inference;

public class ToandevCaptchaOcrTests
{
    [Fact]
    public void Solve_ReadsKnownCaptcha()
    {
        var modelPath = Path.Combine(AppContext.BaseDirectory, "Models", "Toandev", "model.onnx");

        if (!File.Exists(modelPath))
        {
            Assert.Skip("Place model.onnx under OB2CaptchaOcrPlugin\\Models\\Toandev to run this integration test.");
        }

        var imagePath = Path.Combine(AppContext.BaseDirectory, "Examples", "001.gif");
        var base64 = Convert.ToBase64String(File.ReadAllBytes(imagePath));

        var solution = ToandevCaptchaOcr.Solve(base64);

        Assert.Equal("uauwu", solution);
    }
}
