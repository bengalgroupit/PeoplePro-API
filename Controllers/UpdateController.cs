using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PeoplePro.Utils;

namespace PeoplePro.Controllers;

[Route("api/v1/update")]
[ApiController]
public class UpdateController(
    IConfiguration configuration,
    IWebHostEnvironment environment,
    IPushNotifier pushNotifier,
    ILogger<UpdateController> logger)
    : ControllerBase
{
    // The two architectures that the app asks for when it downloads an update.
    private static readonly string[] RequiredArchitectures = ["arm64-v8a", "armeabi-v7a"];

    [HttpGet("check")]
    public IActionResult Check()
    {
        var section = configuration.GetSection("Update");
        var dictionary = new Dictionary<string, object?>();
        foreach (var configurationSection in section.GetChildren().Reverse<IConfigurationSection>())
            dictionary.Add(JsonNamingPolicy.CamelCase.ConvertName(configurationSection.Key), configurationSection.Value);
        return Ok(dictionary);
    }

    [HttpGet("apk")]
    public IActionResult GetApk(string version, string arch)
    {
        try
        {
            // Construct the APK filename
            var fileName = GetApkFileName(version, arch);
            var path = GetApkPath(fileName);

            // Check if the file exists before attempting to serve it
            if (!System.IO.File.Exists(path))
            {
                return NotFound($"File not found: {fileName}");
            }

            // Serve the file
            var fileStream = System.IO.File.OpenRead(path);
            return File(fileStream, "application/vnd.android.package-archive", fileName);
        }
        catch (Exception ex)
        {
            // Log the exception if necessary
            return StatusCode(500, $"An error occurred: {ex.Message}");
        }
    }

    /// <summary>
    /// Tells every phone that the version in the "Update" section of appsettings.json is ready.
    /// </summary>
    [HttpPost("notify")]
    [Authorize]
    [NotifierOnly]
    public async Task<IActionResult> Notify(CancellationToken cancellationToken)
    {
        var version = configuration["Update:Version"];
        if (string.IsNullOrWhiteSpace(version))
            return Conflict("Update:Version is not set in appsettings.json.");

        // Without this, users who install the update would not be able to log in.
        var allowedVersions = (configuration["Settings:VersionAllow"] ?? "").Split(',', StringSplitOptions.TrimEntries);
        if (!allowedVersions.Contains(version))
            return Conflict($"Version {version} is not in Settings:VersionAllow.");

        var missingFiles = RequiredArchitectures
            .Select(arch => GetApkFileName(version, arch))
            .Where(fileName => !System.IO.File.Exists(GetApkPath(fileName)))
            .ToList();
        if (missingFiles.Count > 0)
            return Conflict($"Upload the APK first. Missing: {string.Join(", ", missingFiles)}");

        if (!pushNotifier.IsConfigured)
            return StatusCode(503, "The Firebase service account file was not found on the server.");

        try
        {
            var messageId = await pushNotifier.SendAppUpdateAsync(
                version, configuration["Update:ReleaseNote"], cancellationToken);
            return Ok(new { version, messageId });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Unable to send the update notification for version {Version}.", version);
            return StatusCode(502, "Firebase did not accept the notification. See the server log.");
        }
    }

    private static string GetApkFileName(string version, string arch) => $"peoplepro.v{version}-{arch}-release.apk";

    private string GetApkPath(string fileName) =>
        Path.Combine(environment.ContentRootPath, "updates", "apk", fileName);
}
