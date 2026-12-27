mergeInto(LibraryManager.library, {
  JulyPoki_Init: function (goNamePtr) {
    var goName = UTF8ToString(goNamePtr);
    try {
      if (window.PokiSDK && typeof window.PokiSDK.init === "function") {
        window.PokiSDK.init()
          .then(function () { SendMessage(goName, "OnPortalInitResult", "1"); })
          .catch(function () { SendMessage(goName, "OnPortalInitResult", "0"); });
      } else {
        SendMessage(goName, "OnPortalInitResult", "1");
      }
    } catch (e) {
      SendMessage(goName, "OnPortalInitResult", "0");
    }
  },

  JulyPoki_LoadingFinished: function () {
    try {
      if (window.PokiSDK && typeof window.PokiSDK.gameLoadingFinished === "function") {
        window.PokiSDK.gameLoadingFinished();
      }
    } catch (e) {}
  },

  JulyPoki_GameplayStart: function () {
    try {
      if (window.PokiSDK && typeof window.PokiSDK.gameplayStart === "function") {
        window.PokiSDK.gameplayStart();
      }
    } catch (e) {}
  },

  JulyPoki_GameplayStop: function () {
    try {
      if (window.PokiSDK && typeof window.PokiSDK.gameplayStop === "function") {
        window.PokiSDK.gameplayStop();
      }
    } catch (e) {}
  },

  JulyPoki_CommercialBreak: function (goNamePtr) {
    var goName = UTF8ToString(goNamePtr);
    try {
      if (window.PokiSDK && typeof window.PokiSDK.commercialBreak === "function") {
        window.PokiSDK.commercialBreak()
          .then(function () { SendMessage(goName, "OnAdResult", "1"); })
          .catch(function () { SendMessage(goName, "OnAdResult", "0"); });
      } else {
        SendMessage(goName, "OnAdResult", "0");
      }
    } catch (e) {
      SendMessage(goName, "OnAdResult", "0");
    }
  },

  JulyPoki_RewardedBreak: function (goNamePtr) {
    var goName = UTF8ToString(goNamePtr);
    try {
      if (window.PokiSDK && typeof window.PokiSDK.rewardedBreak === "function") {
        window.PokiSDK.rewardedBreak()
          .then(function (success) { SendMessage(goName, "OnAdResult", success ? "1" : "0"); })
          .catch(function () { SendMessage(goName, "OnAdResult", "0"); });
      } else {
        SendMessage(goName, "OnAdResult", "0");
      }
    } catch (e) {
      SendMessage(goName, "OnAdResult", "0");
    }
  }
});
