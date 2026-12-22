using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;

namespace PeoplePro.Utils;

public interface IPushNotifier
{
    /// <summary>True when the Firebase service account file is in place.</summary>
    bool IsConfigured { get; }

    Task<string> SendAppUpdateAsync(string version, string? releaseNote, CancellationToken cancellationToken);
}

/// <summary>
/// Sends push notifications through Firebase Cloud Messaging.
/// "Firebase:CredentialPath" is the service account file: an absolute path,
/// or a path relative to the application folder.
/// </summary>
public class PushNotifier(IConfiguration configuration, IWebHostEnvironment environment) : IPushNotifier
{
    // These two must match the values in the mobile app
    // (push_service.dart and MainActivity.kt).
    private const string AppUpdateTopic = "app_updates";
    private const string AppUpdateChannel = "app_updates";

    private readonly object _lock = new();
    private FirebaseMessaging? _messaging;

    public bool IsConfigured => File.Exists(CredentialPath);

    private string? CredentialPath
    {
        get
        {
            var path = configuration["Firebase:CredentialPath"];
            return string.IsNullOrWhiteSpace(path) ? null : Path.Combine(environment.ContentRootPath, path);
        }
    }

    public Task<string> SendAppUpdateAsync(string version, string? releaseNote, CancellationToken cancellationToken)
    {
        return GetMessaging().SendAsync(BuildAppUpdateMessage(version, releaseNote), cancellationToken);
    }

    private static Message BuildAppUpdateMessage(string version, string? releaseNote)
    {
        return new Message
        {
            Topic = AppUpdateTopic,
            Notification = new FirebaseAdmin.Messaging.Notification
            {
                Title = $"PeoplePro {version} is available",
                Body = string.IsNullOrWhiteSpace(releaseNote) ? "Tap to update." : releaseNote
            },
            Data = new Dictionary<string, string>
            {
                ["type"] = "app_update",
                ["version"] = version
            },
            Android = new AndroidConfig
            {
                Priority = Priority.High,
                CollapseKey = "app_update",
                Notification = new AndroidNotification
                {
                    ChannelId = AppUpdateChannel,
                    // The same tag makes a newer notification replace the older one.
                    Tag = "app_update"
                }
            }
        };
    }

    private FirebaseMessaging GetMessaging()
    {
        lock (_lock)
        {
            if (_messaging != null) return _messaging;

            var credential = CredentialFactory
                .FromFile<ServiceAccountCredential>(CredentialPath!)
                .ToGoogleCredential();
            var app = FirebaseApp.DefaultInstance ?? FirebaseApp.Create(new AppOptions { Credential = credential });
            return _messaging = FirebaseMessaging.GetMessaging(app);
        }
    }
}
