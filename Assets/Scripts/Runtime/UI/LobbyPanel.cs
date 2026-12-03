using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using OnlyUp.Net;

namespace OnlyUp.UI
{
    /// <summary>
    /// Poyga oldidagi oyna: kim tayyorligi, mijozda "Tayyorman", xona egasida "Boshlash" tugmasi
    /// va startdan oldingi sanoq.
    /// </summary>
    public class LobbyPanel : MonoBehaviour
    {
        const float GoTime = 1f;

        MultiplayerGame game;
        GameSession session;
        GameObject window;
        Text title, list, hint, countdown;
        Button action, mode, chain;
        float goLeft;
        bool counting;

        public bool WindowVisible => window.activeSelf;
        public string ListText => list.text;
        public string HintText => hint.text;
        public string CountdownText => countdown.enabled ? countdown.text : "";
        public Button ActionButton => action;
        public Button ModeButton => mode;
        public Button ChainButton => chain;

        public void Configure(MultiplayerGame newGame, GameSession newSession)
        {
            game = newGame;
            session = newSession;
            // Asosiy HUD ustida turadi (telefon tugmalari bosishni to'sib qo'ymasin), pauzada esa yashiriladi.
            var canvas = UiKit.CreateCanvas("LobbyCanvas", 1).transform;
            canvas.SetParent(transform, false);

            var panel = UiKit.Box(canvas, "LobbyWindow", new Vector2(0.5f, 0.5f), new Vector2(0f, -20f),
                new Vector2(760f, 780f), UiKit.Panel);
            window = panel.gameObject;
            var heading = UiKit.Label(panel, "RACE LOBBY", new Vector2(0f, 325f), new Vector2(700f, 70f), 56,
                UiKit.Accent);
            heading.fontStyle = FontStyle.Bold;
            title = UiKit.Label(panel, "", new Vector2(0f, 250f), new Vector2(700f, 50f), 36);
            list = UiKit.Label(panel, "", new Vector2(0f, 45f), new Vector2(680f, 340f), 32,
                null, TextAnchor.UpperCenter);
            hint = UiKit.Label(panel, "", new Vector2(0f, -165f), new Vector2(700f, 80f), 28, UiKit.Muted);
            action = UiKit.Button(panel, "LobbyAction", "", new Vector2(0f, -255f), new Vector2(560f, 90f),
                Press, UiKit.Accent, 40);
            var small = new Vector2(224f, 64f);
            UiKit.Button(panel, "LobbyMenu", "Menu", new Vector2(-236f, -345f), small,
                () => session.SetPaused(true), null, 24);
            mode = UiKit.Button(panel, "LobbyMode", "", new Vector2(0f, -345f), small, ToggleMode, null, 24);
            chain = UiKit.Button(panel, "LobbyChain", "", new Vector2(236f, -345f), small, ToggleChain, null, 24);

            countdown = UiKit.Label(canvas, "", new Vector2(0f, 180f), new Vector2(900f, 220f), 170, UiKit.Accent);
            countdown.fontStyle = FontStyle.Bold;
            var shadow = countdown.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(5f, -5f);
            countdown.enabled = false;
            Refresh();
        }

        void Press()
        {
            var room = game.Room;
            if (room.IsHost) room.StartRace();
            else if (room.Players.TryGetValue(room.LocalId, out var me)) room.SetReady(!me.IsReady);
            // Tanlangan tugma qolsa, Space uni qayta "bosib" yuboradi.
            EventSystem.current?.SetSelectedGameObject(null);
        }

        void ToggleMode()
        {
            game.Room.SetFlood(!game.Room.IsFlood);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        void ToggleChain()
        {
            game.Room.SetChain(!game.Room.IsChain);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        void LateUpdate()
        {
            if (game == null || game.Room == null || game.Room.Closed) return;
            Refresh();
            var pad = Gamepad.current;
            if (window.activeSelf && action.interactable && pad != null && pad.selectButton.wasPressedThisFrame)
                Press();
        }

        void Refresh()
        {
            var room = game.Room;
            window.SetActive(room.InLobby && !session.Paused);
            ShowCountdown(room);
            if (!window.activeSelf) return;

            title.text = $"Room code: {room.Code}";
            UiKit.SetText(mode, room.IsFlood ? "Mode: Flood" : "Mode: Classic");
            mode.interactable = room.IsHost;
            UiKit.SetText(chain, room.IsChain ? "Chain: on" : "Chain: off");
            chain.interactable = room.IsHost;
            list.text = string.Join("\n", room.Players.OrderBy(p => p.Key).Select(pair =>
            {
                string mine = pair.Key == room.LocalId ? " (you)" : "";
                string state = pair.Key == 0 ? "host" : pair.Value.IsReady ? "READY" : "not ready";
                return $"{pair.Value.Name}{mine}  -  {state}";
            }));

            bool ready = room.Players.TryGetValue(room.LocalId, out var me) && me.IsReady;
            if (room.IsHost)
            {
                UiKit.SetText(action, "Start race");
                action.interactable = room.CanStartRace;
                hint.text = room.Players.Count < NetRoom.MinRacers
                    ? "Send the room code to your friends"
                    : room.IsChain && room.Players.Count != NetRoom.ChainPlayers
                    ? "A chain race needs exactly 2 players"
                    : room.CanStartRace
                        ? "Everyone is ready!"
                        : $"Waiting for players to get ready ({room.ReadyCount}/{room.Players.Count - 1})";
            }
            else
            {
                UiKit.SetText(action, ready ? "Cancel ready" : "I'm ready");
                action.interactable = true;
                hint.text = ready ? "Waiting for the host to start" : "Press the button when you are ready";
            }
        }

        void ShowCountdown(NetRoom room)
        {
            float left = room.CountdownLeft;
            if (left > 0f)
            {
                counting = true;
                goLeft = GoTime;
                countdown.text = Mathf.CeilToInt(left).ToString();
            }
            else if (counting && room.Racing && goLeft > 0f)
            {
                goLeft -= Time.unscaledDeltaTime;
                countdown.text = "GO!";
            }
            else counting = false;
            countdown.enabled = counting && !session.Paused;
        }
    }
}
