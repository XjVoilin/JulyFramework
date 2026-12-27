mergeInto(LibraryManager.library, {
  JulyCG_Init: function (goNamePtr) {
    var goName = UTF8ToString(goNamePtr);
    var emitMute = function (muted) {
      try {
        SendMessage(goName, "OnPortalAudioMuteChanged", muted ? "1" : "0");
      } catch (e) {}
    };

    var parseMuteFromSettings = function (arg1, arg2) {
      if (arg1 && typeof arg1 === "object" && typeof arg1.muteAudio !== "undefined") {
        return !!arg1.muteAudio;
      }
      if (arg1 === "muteAudio") {
        return !!arg2;
      }
      return null;
    };

    var readQueryMuteFallback = function () {
      try {
        var search = (window.location && window.location.search) ? window.location.search : "";
        return /[?&]muteAudio=(1|true)(&|$)/i.test(search);
      } catch (e) {
        return false;
      }
    };

    var bindSettingsListener = function () {
      try {
        var gameApi = window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game;
        if (!gameApi) {
          if (readQueryMuteFallback()) emitMute(true);
          return;
        }

        if (window.__julyCgSettingsListener && typeof gameApi.removeSettingsChangeListener === "function") {
          gameApi.removeSettingsChangeListener(window.__julyCgSettingsListener);
          window.__julyCgSettingsListener = null;
        }

        var listener = function (arg1, arg2) {
          var muted = parseMuteFromSettings(arg1, arg2);
          if (muted !== null) {
            emitMute(muted);
          }
        };

        if (typeof gameApi.addSettingsChangeListener === "function") {
          window.__julyCgSettingsListener = listener;
          gameApi.addSettingsChangeListener(listener);
        }

        if (gameApi.settings && typeof gameApi.settings.muteAudio !== "undefined") {
          emitMute(!!gameApi.settings.muteAudio);
        } else if (readQueryMuteFallback()) {
          emitMute(true);
        }
      } catch (e) {}
    };

    try {
      if (window.CrazyGames && window.CrazyGames.SDK && typeof window.CrazyGames.SDK.init === "function") {
        Promise.resolve(window.CrazyGames.SDK.init())
          .then(function () {
            bindSettingsListener();
            SendMessage(goName, "OnPortalInitResult", "1");
          })
          .catch(function () {
            if (readQueryMuteFallback()) emitMute(true);
            SendMessage(goName, "OnPortalInitResult", "0");
          });
      } else {
        bindSettingsListener();
        SendMessage(goName, "OnPortalInitResult", "1");
      }
    } catch (e) {
      SendMessage(goName, "OnPortalInitResult", "0");
    }
  },

  JulyCG_Shutdown: function () {
    try {
      var gameApi = window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game;
      if (gameApi && window.__julyCgSettingsListener && typeof gameApi.removeSettingsChangeListener === "function") {
        gameApi.removeSettingsChangeListener(window.__julyCgSettingsListener);
      }
      window.__julyCgSettingsListener = null;
    } catch (e) {}
  },

  JulyCG_LoadingStop: function () {
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game) {
        if (typeof window.CrazyGames.SDK.game.loadingStop === "function") {
          window.CrazyGames.SDK.game.loadingStop();
        }
      }
    } catch (e) {}
  },

  JulyCG_GameplayStart: function () {
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game) {
        window.CrazyGames.SDK.game.gameplayStart();
      }
    } catch (e) {}
  },

  JulyCG_GameplayStop: function () {
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game) {
        window.CrazyGames.SDK.game.gameplayStop();
      }
    } catch (e) {}
  },

  JulyCG_HappyTime: function () {
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.game) {
        window.CrazyGames.SDK.game.happytime();
      }
    } catch (e) {}
  },

  JulyCG_RequestAd: function (goNamePtr, adTypePtr) {
    var goName = UTF8ToString(goNamePtr);
    var adType = UTF8ToString(adTypePtr);
    var settled = false;
    var finish = function (ok) {
      if (settled) return;
      settled = true;
      SendMessage(goName, "OnAdResult", ok ? "1" : "0");
    };
    try {
      if (window.CrazyGames && window.CrazyGames.SDK && window.CrazyGames.SDK.ad) {
        window.CrazyGames.SDK.ad.requestAd(adType, {
          adStarted: function () {},
          adFinished: function () { finish(true); },
          adError: function () { finish(false); }
        });
      } else {
        finish(false);
      }
    } catch (e) {
      finish(false);
    }
  }
});
