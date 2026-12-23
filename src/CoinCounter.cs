using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.UI;

namespace WorkerCounter;

// Number of coins to the right of the game's own coin bag. It appears and disappears together with the bag.
public class CoinCounter : MonoBehaviour
{
    private static readonly Color CoinGold = new(1.00f, 0.80f, 0.32f, 1f); // bright side of the game's coin sprite

    private GameObject _canvas;
    private Text _text;
    private float _nextRefresh;
    private bool _loggedBag;
    private readonly HashSet<string> _loggedErrors = new();

    public CoinCounter(IntPtr ptr) : base(ptr) { }

    private void LateUpdate()
    {
        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + 0.05f;
        var show = false;
        try { show = CounterOverlay.Visible && Plugin.ShowCoins.Value && Refresh(); }
        catch (Exception e) { if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e); }
        if (_canvas != null && _canvas.activeSelf != show) _canvas.SetActive(show);
    }

    [HideFromIl2Cpp]
    private bool Refresh()
    {
        if (!CounterOverlay.TryGetKingdom(out var kingdom)) return false;
        var player = CounterOverlay.LocalPlayer(kingdom);
        var wallet = player == null ? null : player.wallet;
        var bag = wallet == null ? null : wallet._currencyBag;
        if (bag == null || !bag.gameObject.activeInHierarchy || bag.CurrentFadeState == CurrencyBag.FadeState.Hidden) return false;
        var interfaceCam = bag.CachedInterfaceCam;
        var camera = interfaceCam == null ? null : interfaceCam.InterfaceCam;
        var front = bag._front;
        if (camera == null || front == null) return false;

        if (_canvas == null)
        {
            _canvas = Ui.NewCanvas("CoinCounterCanvas");
            _text = Ui.NewText(_canvas.transform, TextAnchor.MiddleLeft);
            _text.color = CoinGold;
        }

        // The bag is drawn by its own camera into a texture that fills the screen, so use relative coordinates.
        var bounds = front.bounds;
        var edge = camera.WorldToScreenPoint(new Vector3(bounds.max.x, bounds.center.y, bounds.center.z));
        var size = Ui.RowSize;
        var x = edge.x / camera.pixelWidth * Screen.width + size * 0.2f;
        var y = (1f - edge.y / camera.pixelHeight) * Screen.height - size / 2f;
        y = Math.Max(y, Ui.RowTop + size * 1.1f); // never on top of the unit row

        var value = wallet.Coins.ToString();
        if (_text.text != value) _text.text = value;
        _text.fontSize = (int)(size * 0.75f);
        Ui.Place(_text.gameObject, x, y, size * 3f, size);
        if (!_loggedBag) { _loggedBag = true; Plugin.Logger.LogInfo($"Coin bag '{bag.name}': {value} coins, number at {x:0},{y:0} on a {Screen.width}x{Screen.height} screen"); }
        return true;
    }
}
