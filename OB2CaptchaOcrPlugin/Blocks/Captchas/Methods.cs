using RuriLib.Attributes;
using RuriLib.Logging;
using RuriLib.Models.Bots;
using System;

namespace OB2CaptchaOcrPlugin.Blocks.Captchas;

[BlockCategory("Captcha OCR", "Blocks for solving captchas with local OCR models", "#7df9ff")]
public static class Methods
{
    [Block("Solves an image captcha using a local OCR model", id = nameof(SolveLocalImageCaptcha),
        name = "Solve Local Image Captcha")]
    public static string SolveLocalImageCaptcha(
        BotData data,
        [BlockParam("Base64", "The base64-encoded captcha image")] string base64,
        [BlockParam("Model", "The local OCR model to use")] CaptchaOcrModel model = CaptchaOcrModel.Toandev)
    {
        data.Logger.LogHeader();
        data.Logger.Log($"Selected OCR model: {model}", LogColors.ElectricBlue);

        if (string.IsNullOrWhiteSpace(base64))
        {
            throw new ArgumentException("The captcha image cannot be empty", nameof(base64));
        }

        throw new NotSupportedException("Local captcha OCR inference has not been implemented yet");
    }
}
