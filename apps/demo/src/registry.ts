import { z } from "zod";
import { defineGame, GameRegistry } from "@syncro/client";

export const leaderboardEntrySchema = z.object({
  playerId: z.string(),
  playerName: z.string(),
  correctAnswers: z.number(),
  avgAnswerTimeMs: z.number().nullable(),
});
export type ArithmeticLeaderboardEntry = z.infer<typeof leaderboardEntrySchema>;

export const arithmeticPublicStateSchema = z.object({
  phase: z.enum(["countdown", "playing", "finished"]),
  secondsRemaining: z.number(),
  leaderboard: z.array(leaderboardEntrySchema),
});
export type ArithmeticPublicState = z.infer<typeof arithmeticPublicStateSchema>;

export const arithmeticPrivateStateSchema = z.discriminatedUnion("phase", [
  z.object({
    phase: z.literal("waiting"),
    secondsRemaining: z.number().default(0),
  }),
  z.object({
    phase: z.enum(["countdown", "playing", "finished"]),
    operandA: z.number().nullable().optional(),
    operator: z.string().nullable().optional(),
    operandB: z.number().nullable().optional(),
    correctAnswers: z.number(),
    secondsRemaining: z.number(),
  }),
]);
export type ArithmeticPrivateState = z.infer<typeof arithmeticPrivateStateSchema>;

export const arithmeticGame = defineGame("arithmetic", {
  publicState: arithmeticPublicStateSchema,
  privateState: arithmeticPrivateStateSchema,
});

export const registry = new GameRegistry();
registry.registerGame(arithmeticGame);
