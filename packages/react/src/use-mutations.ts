import { useMutation } from "@tanstack/react-query";
import { useSyncro } from "./use-syncro.js";

export function useCreateLobby() {
  const { createLobby } = useSyncro();
  return useMutation({
    mutationFn: (playerName?: string) =>
      createLobby(playerName, { throwOnError: true }),
  });
}

export function useJoinByInviteCode() {
  const { joinByInviteCode } = useSyncro();
  return useMutation({
    mutationFn: ({
      inviteCode,
      userName,
    }: {
      inviteCode: string;
      userName?: string;
    }) => joinByInviteCode(inviteCode, userName, { throwOnError: true }),
  });
}
