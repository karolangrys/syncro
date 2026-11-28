using System.Text.Json;

namespace Syncro.Runtime.Abstractions;

public interface IPrivateViewRenderer
{
    JsonElement? RenderPrivateView(GameState state, string playerId);
}
