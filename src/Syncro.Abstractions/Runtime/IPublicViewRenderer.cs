using System.Text.Json;

namespace Syncro.Runtime.Abstractions;

public interface IPublicViewRenderer
{
    JsonElement? RenderPublicView(GameState state);
}
