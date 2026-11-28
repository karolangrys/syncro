import type { z } from "zod";

export interface GameDefinition<TPublic, TPrivate> {
  publicState: z.ZodType<TPublic, z.ZodTypeDef, unknown>;
  privateState?: z.ZodType<TPrivate, z.ZodTypeDef, unknown>;
}

export interface TypedGameHandle<TPublic, TPrivate>
  extends GameDefinition<TPublic, TPrivate> {
  readonly gameType: string;
}

export function defineGame<TPublic, TPrivate = unknown>(
  gameType: string,
  def: GameDefinition<TPublic, TPrivate>,
): TypedGameHandle<TPublic, TPrivate> {
  return {
    gameType,
    publicState: def.publicState,
    privateState: def.privateState,
  };
}

export class GameRegistry {
  private definitions = new Map<string, GameDefinition<unknown, unknown>>();

  register<TPublic, TPrivate = unknown>(
    gameType: string,
    def: GameDefinition<TPublic, TPrivate>,
  ): TypedGameHandle<TPublic, TPrivate> {
    this.definitions.set(gameType, def as GameDefinition<unknown, unknown>);
    return { gameType, ...def };
  }

  registerGame<TPublic, TPrivate>(
    handle: TypedGameHandle<TPublic, TPrivate>,
  ): TypedGameHandle<TPublic, TPrivate> {
    this.definitions.set(
      handle.gameType,
      handle as GameDefinition<unknown, unknown>,
    );
    return handle;
  }

  getDefinition(
    gameType: string,
  ): GameDefinition<unknown, unknown> | undefined {
    return this.definitions.get(gameType);
  }
}
