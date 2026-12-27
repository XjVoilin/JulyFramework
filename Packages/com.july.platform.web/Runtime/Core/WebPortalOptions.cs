using System;
using UnityEngine;

namespace July.Platform.Web
{
    [Serializable]
    public sealed class WebPortalOptions
    {
        [Tooltip("Target overseas web portal. Editor defaults to Mock unless overridden.")]
        public WebPortalKind Portal = WebPortalKind.Mock;

        [Tooltip("Minimum seconds after boot before the first interstitial ad is allowed.")]
        [Min(0f)]
        public float FirstInterstitialDelaySeconds = 90f;

        [Tooltip("Minimum seconds between two interstitial ads (Web portals require >= 120s).")]
        [Min(0f)]
        public float InterstitialCooldownSeconds = 120f;

        [Tooltip("Safety timeout in seconds if a portal JS SDK never invokes its callback (e.g. AdBlock). Must exceed 30s rewarded videos.")]
        [Min(1f)]
        public float AdTimeoutSeconds = 60f;

        [Tooltip("Simulated ad outcome when running with Mock driver.")]
        public WebPortalMockBehavior MockBehavior = WebPortalMockBehavior.AlwaysComplete;

        [Tooltip("Simulated delay in seconds for Mock ads (0 for instant tests).")]
        [Min(0f)]
        public float MockAdDelaySeconds = 0.25f;

        public static WebPortalOptions Default => new WebPortalOptions();
    }
}
