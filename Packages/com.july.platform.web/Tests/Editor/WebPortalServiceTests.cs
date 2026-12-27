using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace July.Platform.Web.Tests
{
    public sealed class WebPortalServiceTests
    {
        private sealed class FakePauseHook : IWebPortalPauseHook
        {
            public int SuspendCount;
            public int ResumeCount;
            public int PortalMuteToggleCount;
            public bool IsPortalMuted;
            public int Depth => SuspendCount - ResumeCount;
            public void SuspendForAdOrBlur() => SuspendCount++;
            public void ResumeAfterAdOrFocus() => ResumeCount++;
            public void SetPortalAudioMuted(bool muted)
            {
                IsPortalMuted = muted;
                PortalMuteToggleCount++;
            }
        }

        private sealed class FakeDriver : IWebPortalDriver
        {
            public WebPortalKind Kind => WebPortalKind.CrazyGames;
            public event Action<bool> PortalAudioMutedChanged;
            public event Action<bool> PortalPausedChanged;

            public int LoadingCalls;
            public int GameplayStartCalls;
            public int GameplayStopCalls;
            public int InterstitialCalls;
            public int RewardedCalls;
            public Func<CancellationToken, UniTask<bool>> OnInterstitial;
            public Func<CancellationToken, UniTask<bool>> OnRewarded;

            public void EmitPortalAudioMuted(bool muted) => PortalAudioMutedChanged?.Invoke(muted);
            public void EmitPortalPaused(bool paused) => PortalPausedChanged?.Invoke(paused);

            public UniTask InitializeAsync(CancellationToken ct) => UniTask.CompletedTask;
            public void NotifyLoadingFinished() => LoadingCalls++;
            public void NotifyGameplayStart() => GameplayStartCalls++;
            public void NotifyGameplayStop() => GameplayStopCalls++;
            public void NotifyHappyTime() { }
            public UniTask<bool> RequestInterstitialAsync(CancellationToken ct)
            {
                InterstitialCalls++;
                return OnInterstitial != null ? OnInterstitial(ct) : UniTask.FromResult(true);
            }
            public UniTask<bool> RequestRewardedAsync(CancellationToken ct)
            {
                RewardedCalls++;
                return OnRewarded != null ? OnRewarded(ct) : UniTask.FromResult(true);
            }
            public void Shutdown() { }
        }

        [Test]
        public void InterstitialRespectsGracePeriodAndCooldown()
        {
            double now = 0;
            var driver = new FakeDriver();
            var pause = new FakePauseHook();
            var options = new WebPortalOptions
            {
                FirstInterstitialDelaySeconds = 90f,
                InterstitialCooldownSeconds = 120f,
            };
            var service = new WebPortalService(driver, options, pause, () => now, listenApplicationFocus: false);
            service.Init();

            // Within 90s grace period -> skipped
            now = 30;
            Assert.That(service.ShowInterstitialAsync().GetAwaiter().GetResult(), Is.False);
            Assert.That(driver.InterstitialCalls, Is.EqualTo(0));

            // After grace period -> shown
            now = 95;
            Assert.That(service.ShowInterstitialAsync().GetAwaiter().GetResult(), Is.True);
            Assert.That(driver.InterstitialCalls, Is.EqualTo(1));
            Assert.That(pause.SuspendCount, Is.EqualTo(1));
            Assert.That(pause.Depth, Is.EqualTo(0));

            // Within 120s cooldown -> skipped
            now = 180;
            Assert.That(service.ShowInterstitialAsync().GetAwaiter().GetResult(), Is.False);
            Assert.That(driver.InterstitialCalls, Is.EqualTo(1));

            // After 120s cooldown -> shown again
            now = 220;
            Assert.That(service.ShowInterstitialAsync().GetAwaiter().GetResult(), Is.True);
            Assert.That(driver.InterstitialCalls, Is.EqualTo(2));
            Assert.That(pause.Depth, Is.EqualTo(0));
            service.Shutdown();
        }

        [Test]
        public void AdFailureRestoresPauseAndGameplayStateSafely()
        {
            var driver = new FakeDriver
            {
                OnRewarded = _ => throw new InvalidOperationException("SDK blocked by AdBlock"),
            };
            var pause = new FakePauseHook();
            var service = new WebPortalService(driver, WebPortalOptions.Default, pause, () => 200, listenApplicationFocus: false);
            service.Init();
            service.NotifyGameplayStart();

            var result = service.ShowRewardedAsync().GetAwaiter().GetResult();

            Assert.That(result, Is.False);
            Assert.That(service.IsAdShowing, Is.False);
            Assert.That(pause.SuspendCount, Is.EqualTo(1));
            Assert.That(pause.Depth, Is.EqualTo(0));
            Assert.That(driver.GameplayStopCalls, Is.EqualTo(1));
            Assert.That(driver.GameplayStartCalls, Is.EqualTo(2)); // initial + restored after ad
            service.Shutdown();
        }

        [Test]
        public void ReentrantAdRequestIsBlockedWhileAnotherAdRuns()
        {
            var pending = new UniTaskCompletionSource<bool>();
            var driver = new FakeDriver
            {
                OnRewarded = _ => pending.Task,
            };
            var pause = new FakePauseHook();
            var service = new WebPortalService(driver, WebPortalOptions.Default, pause, () => 200, listenApplicationFocus: false);
            service.Init();

            var first = service.ShowRewardedAsync();
            Assert.That(service.IsAdShowing, Is.True);

            var secondResult = service.ShowRewardedAsync().GetAwaiter().GetResult();
            Assert.That(secondResult, Is.False);
            Assert.That(driver.RewardedCalls, Is.EqualTo(1));

            pending.TrySetResult(true);
            Assert.That(first.GetAwaiter().GetResult(), Is.True);
            Assert.That(service.IsAdShowing, Is.False);
            Assert.That(pause.Depth, Is.EqualTo(0));
            service.Shutdown();
        }

        [Test]
        public void PortalAudioMuteOverridesAudioWithoutSuspendingGameplay()
        {
            var driver = new FakeDriver();
            var pause = new FakePauseHook();
            var service = new WebPortalService(driver, WebPortalOptions.Default, pause, () => 200, listenApplicationFocus: false);
            service.Init();
            service.NotifyGameplayStart();

            bool? observed = null;
            service.PortalAudioMutedChanged += muted => observed = muted;

            driver.EmitPortalAudioMuted(true);
            Assert.That(service.IsPortalAudioMuted, Is.True);
            Assert.That(pause.IsPortalMuted, Is.True);
            Assert.That(pause.SuspendCount, Is.EqualTo(0), "Portal muteAudio must not freeze Time.timeScale");
            Assert.That(driver.GameplayStopCalls, Is.EqualTo(0));
            Assert.That(observed, Is.True);

            // Duplicate signal is idempotent
            driver.EmitPortalAudioMuted(true);
            Assert.That(pause.PortalMuteToggleCount, Is.EqualTo(1));

            driver.EmitPortalAudioMuted(false);
            Assert.That(service.IsPortalAudioMuted, Is.False);
            Assert.That(pause.IsPortalMuted, Is.False);
            Assert.That(observed, Is.False);
            service.Shutdown();
        }

        [Test]
        public void PortalPauseAndAdOverlapSuspendsAndResumesExactlyOnce()
        {
            var pending = new UniTaskCompletionSource<bool>();
            var driver = new FakeDriver
            {
                OnRewarded = _ => pending.Task,
            };
            var pause = new FakePauseHook();
            var service = new WebPortalService(driver, WebPortalOptions.Default, pause, () => 200, listenApplicationFocus: false);
            service.Init();
            service.NotifyGameplayStart();

            // Ad begins -> suspend once, gameplay stop once
            var adTask = service.ShowRewardedAsync();
            Assert.That(pause.SuspendCount, Is.EqualTo(1));
            Assert.That(pause.Depth, Is.EqualTo(1));
            Assert.That(driver.GameplayStopCalls, Is.EqualTo(1));

            // Yandex emits game_api_pause during ad -> must remain suspended without double stop
            driver.EmitPortalPaused(true);
            Assert.That(service.IsPortalPaused, Is.True);
            Assert.That(pause.SuspendCount, Is.EqualTo(1));
            Assert.That(driver.GameplayStopCalls, Is.EqualTo(1));

            // Ad closes before game_api_resume arrives -> must stay suspended until portal resumes
            pending.TrySetResult(true);
            Assert.That(adTask.GetAwaiter().GetResult(), Is.True);
            Assert.That(pause.Depth, Is.EqualTo(1));
            Assert.That(driver.GameplayStartCalls, Is.EqualTo(1));

            // Portal resumes -> resume once and restore gameplay start
            driver.EmitPortalPaused(false);
            Assert.That(service.IsPortalPaused, Is.False);
            Assert.That(pause.Depth, Is.EqualTo(0));
            Assert.That(driver.GameplayStartCalls, Is.EqualTo(2));
            service.Shutdown();
        }

        [Test]
        public void PortalPauseDoesNotStartGameplayWhenGameWasIdle()
        {
            var driver = new FakeDriver();
            var pause = new FakePauseHook();
            var service = new WebPortalService(driver, WebPortalOptions.Default, pause, () => 200, listenApplicationFocus: false);
            service.Init();

            driver.EmitPortalPaused(true);
            Assert.That(pause.Depth, Is.EqualTo(1));
            Assert.That(driver.GameplayStopCalls, Is.EqualTo(0));

            driver.EmitPortalPaused(false);
            Assert.That(pause.Depth, Is.EqualTo(0));
            Assert.That(driver.GameplayStartCalls, Is.EqualTo(0));
            service.Shutdown();
        }
    }
}
