using Microsoft.AspNetCore.SignalR;
using TreeLightsWeb.BackgroundTaskManagement.Effects;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    public class TreeHub(MusicLevels musicLevels, PhoneMotion phoneMotion) : Hub
    {
        /// <summary>The music page calls this about 30 times a second with what it's hearing (see <see cref="MusicLevels"/>).</summary>
        public void SendMusicLevels(float bass, float mid, float treble, int beats) => musicLevels.Update(bass, mid, treble, beats);

        /// <summary>Claims ownership of the shared phone motion stream for the calling phone connection.</summary>
        public void ClaimPhoneMotion() => phoneMotion.Claim(Context.ConnectionId);

        /// <summary>Releases ownership of the shared phone motion stream if the calling connection owns it.</summary>
        public void ReleasePhoneMotion() => phoneMotion.Release(Context.ConnectionId);

        /// <summary>
        /// A phone control page calls this about 30 times a second with its accelerometer reading (see <see cref="PhoneMotion"/>).
        /// </summary>
        public void SendPhoneMotion(float accelX, float accelY, float accelZ,
                                    float? alpha = null, float? beta = null, float? gamma = null) =>
            phoneMotion.Update(Context.ConnectionId, accelX, accelY, accelZ, alpha, beta, gamma);

        /// <summary>A phone control page calls this when its on-screen button is pressed or let go.</summary>
        public void SetPhoneButton(bool down) => phoneMotion.SetButton(Context.ConnectionId, down);

        /// <summary>The phone page for a game (Target Practice) calls this a few times a second to show the score.</summary>
        public PhoneGameSnapshot GetPhoneGame() => phoneMotion.Game.Read();

        /// <summary>A phone control page calls this when a colour is picked on its screen (#RRGGBB, or null to stop using one).</summary>
        public void SetPhoneColour(string? colour) =>
            phoneMotion.SetColour(Context.ConnectionId,
                PaletteSampler.TryParseHex(colour, out var rgb) ? rgb : null);

        /// <summary>A phone control page calls this when a brush size is picked on its screen (a multiple of the usual size, or null for the usual size).</summary>
        public void SetPhoneBrushSize(float? size) => phoneMotion.SetBrushSize(Context.ConnectionId, size);

        public override Task OnDisconnectedAsync(Exception? exception)
        {
            phoneMotion.Release(Context.ConnectionId);
            return base.OnDisconnectedAsync(exception);
        }
    }
}
