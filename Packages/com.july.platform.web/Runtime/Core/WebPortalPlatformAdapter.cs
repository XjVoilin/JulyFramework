using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using July.Arch;

namespace July.Platform.Web
{
    /// <summary>
    /// Bridges IWebPortalService into July.Platform's legacy IADsService contract so generic UI
    /// calling IPlatformSystem.GetService&lt;IADsService&gt;() works identically on Web portals.
    /// </summary>
    internal sealed class WebPortalADsBridge : IADsService, ICanEvent
    {
        private readonly IWebPortalService _portal;

        public WebPortalADsBridge(IWebPortalService portal)
        {
            _portal = portal ?? throw new ArgumentNullException(nameof(portal));
        }

        public bool HasRewardedAd() => !_portal.IsAdShowing;

        public void PlayRewardedAd()
        {
            PlayRewardedInternalAsync().Forget();
        }

        private async UniTaskVoid PlayRewardedInternalAsync()
        {
            var completed = await _portal.ShowRewardedAsync();
            this.Publish(new RewardedAdResultEvent(completed, completed));
        }
    }

    /// <summary>
    /// IPlatformAdapter implementation that registers IWebPortalService alongside all standard
    /// DefaultPlatformAdapter fallback services inside July.Platform.PlatformSystem.
    /// </summary>
    public sealed class WebPortalPlatformAdapter : IPlatformAdapter
    {
        private readonly WebPortalOptions _options;
        private readonly IWebPortalDriver _customDriver;
        private readonly DefaultPlatformAdapter _fallback;

        public int PlatformType => (int)_options.Portal;

        public WebPortalPlatformAdapter(WebPortalOptions options = null, IWebPortalDriver customDriver = null)
        {
            _options = options ?? WebPortalOptions.Default;
            _customDriver = customDriver;
            _fallback = new DefaultPlatformAdapter(PlatformType);
        }

        public async UniTask ConfigureAsync(PlatformServiceRegistry registry, CancellationToken cancellationToken)
        {
            await _fallback.ConfigureAsync(registry, cancellationToken);
            var driver = _customDriver ?? CreateDriver(_options);
            var webPortal = new WebPortalService(driver, _options);
            registry.Register<IWebPortalService>(webPortal, replace: true);
            registry.Register<IADsService>(new WebPortalADsBridge(webPortal), replace: true);
        }

        public void VibrateShort(VibrateType type) => _fallback.VibrateShort(type);
        public void VibrateLong() => _fallback.VibrateLong();
        public void Shutdown() => _fallback.Shutdown();

        public static IWebPortalDriver CreateDriver(WebPortalOptions options)
        {
            var portal = options?.Portal ?? WebPortalKind.Mock;
#if UNITY_EDITOR
            // Editor always uses Mock unless Itch (which is also a no-op) is explicitly selected.
            return portal == WebPortalKind.Itch
                ? new ItchWebPortalDriver()
                : new MockWebPortalDriver(options);
#else
            return portal switch
            {
                WebPortalKind.Itch => new ItchWebPortalDriver(),
                WebPortalKind.CrazyGames => new CrazyGamesWebPortalDriver(),
                WebPortalKind.Poki => new PokiWebPortalDriver(),
                WebPortalKind.Yandex => new YandexWebPortalDriver(),
                _ => new MockWebPortalDriver(options),
            };
#endif
        }
    }
}
