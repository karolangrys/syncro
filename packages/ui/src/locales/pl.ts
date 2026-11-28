import type { SyncroTranslations } from "./en.js";

export const plTranslations: SyncroTranslations = {
  createLobby: {
    title: "Utwórz Lobby",
    playerNamePlaceholder: "Twoje imię (opcjonalnie)",
    button: "Utwórz",
  },
  joinLobby: {
    title: "Dołącz do Lobby",
    inviteCodePlaceholder: "Kod zaproszenia",
    button: "Dołącz",
  },
  connectionStatus: {
    disconnected: "Rozłączony",
    connecting: "Łączenie...",
    connected: "Połączony",
    reconnecting: "Ponowne łączenie...",
    error: "Błąd",
  },
  lobbyView: {
    title: "Lobby",
    copyInviteCode: "Kopiuj kod zaproszenia",
    copied: "Skopiowano!",
    playersHeading: "Gracze",
    youSuffix: "(Ty)",
    hostBadge: "Host",
    readyBadge: "Gotowy",
    notReadyBadge: "Niegotowy",
    kickPlayer: "Wyrzuć gracza",
    makeHost: "Przekaż hosta",
    gameHeading: "Gra",
    selectGamePlaceholder: "Wybierz grę",
    markReady: "Gotowy",
    markUnready: "Cofnij gotowość",
    startGame: "Rozpocznij grę",
    leaveLobby: "Opuść lobby",
    abortGame: "Przerwij grę",
  },
  leaderboard: {
    rank: "#",
    player: "Gracz",
    score: "Wynik",
    avgTime: "Śr. czas",
  },
  gameDebug: {
    title: "Debug",
    lobbyId: "ID Lobby",
    gameId: "ID Gry",
    revision: "Rewizja",
    gameType: "Typ Gry",
    lastError: "Ostatni Błąd",
  },
};
