using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

namespace GameJam.MorePlayers
{
    // One short-lived native arrow per target. Never reuse a death or victory icon.
    internal sealed class PlayerCue : MonoBehaviour
    {
        private AsyncOperationHandle<Sprite> sprite;
        private Image arrow;
        private CharacterBase actor;
        private Camera uiCamera;
        private float elapsed;
        private const float Duration = 2.2f;

        internal static bool IsHumanHere(GamePlayer player) => player.IsLocalPlayer && !player.IsAI;

        internal static void Follow(CharacterBase local)
        {
            var cue = Create(GameManager.UIController.MinigameUIRoot, 64f);
            var canvas = cue.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                cue.uiCamera = canvas.rootCanvas.worldCamera;
            cue.actor = local;
        }

        internal static void Portrait(RectTransform portrait)
        {
            var rect = Create(portrait, 40f).arrow.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.15f, .5f);
            rect.localRotation = Quaternion.Euler(0, 0, 90);
        }

        internal static void Result(RectTransform stage, Vector2 feet, float pitch)
        {
            // Tall hats nearly touch the rewards above them. Point in from the side.
            var cue = Create(stage, Mathf.Min(54f, pitch * .26f));
            cue.elapsed = -1.25f; // Native characters start fading in after one second.
            cue.arrow.rectTransform.anchoredPosition = feet + new Vector2(-pitch * .34f, 110f);
            cue.arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
        }

        private static PlayerCue Create(Transform parent, float size)
        {
            var go = new GameObject("MorePlayers Local Player", typeof(RectTransform), typeof(Image), typeof(Outline));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var cue = go.AddComponent<PlayerCue>();
            var image = cue.arrow = go.GetComponent<Image>();
            image.enabled = false;
            image.raycastTarget = false;
            image.color = new Color(1f, .87f, .16f);
            image.rectTransform.sizeDelta = Vector2.one * size;
            var outline = go.GetComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(2, -2);
            cue.sprite = Addressables.LoadAssetAsync<Sprite>("Assets/Textures/angle-arrow-down.png");
            return cue;
        }

        private bool TrackPlayer()
        {
            if (actor == null || actor.IsDead || GameManager.Minigame == null)
            {
                elapsed = Duration;
                return false;
            }
            var state = GameManager.Minigame.State;
            if (state == MinigameControllerState.Playing) elapsed += Time.deltaTime;
            else if (state != MinigameControllerState.Countdown && state != MinigameControllerState.StartPlay) return false;
            var camera = actor.GetNameTagCamera();
            if (camera == null) return false;
            var screen = camera.WorldToScreenPoint(actor.GetPlayerPosition() + actor.GetPlayerNameTagWorldOffset());
            if (screen.z <= 0 || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)transform.parent, screen, uiCamera, out var point)) return false;
            transform.localPosition = point + Vector2.up * 58f;
            return true;
        }

        private void LateUpdate()
        {
            if (!sprite.IsDone) return;
            if (sprite.Status == AsyncOperationStatus.Failed)
            {
                Destroy(gameObject);
                return;
            }
            if (arrow.sprite == null) arrow.sprite = sprite.Result;
            bool visible = !GameManager.IsGamePaused;
            if (visible)
            {
                if (ReferenceEquals(actor, null)) elapsed += Time.deltaTime;
                else visible = TrackPlayer();
            }
            if (elapsed >= Duration)
            {
                Destroy(gameObject);
                return;
            }
            arrow.enabled = visible && elapsed >= 0 && arrow.sprite != null;
        }

        private void OnDestroy()
        {
            if (sprite.IsValid()) Addressables.Release(sprite);
        }
    }
}
