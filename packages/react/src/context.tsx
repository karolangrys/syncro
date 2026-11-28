import React, { createContext, useContext, useEffect, useMemo, useRef } from "react";
import {
  GameRegistry,
  SyncroDirectoryClient,
  SyncroHubClient,
} from "@syncro/client";

export interface TokenLease {
  token: string;
  expiresAtMs: number;
}

export interface SyncroContextValue {
  registry: GameRegistry;
  directoryClient: SyncroDirectoryClient;
  hubClientRef: React.MutableRefObject<SyncroHubClient | null>;
  tokenLeaseRef: React.MutableRefObject<TokenLease | null>;
}

const SyncroContext = createContext<SyncroContextValue | null>(null);

export interface SyncroProviderProps {
  registry: GameRegistry;
  directoryBaseUrl: string;
  children: React.ReactNode;
}

export function SyncroProvider({
  registry,
  directoryBaseUrl,
  children,
}: SyncroProviderProps) {
  const directoryClient = useMemo(
    () => new SyncroDirectoryClient(directoryBaseUrl),
    [directoryBaseUrl],
  );
  const hubClientRef = useRef<SyncroHubClient | null>(null);
  const tokenLeaseRef = useRef<TokenLease | null>(null);

  useEffect(() => {
    return () => {
      if (hubClientRef.current) {
        hubClientRef.current.disconnect().catch(() => {});
        hubClientRef.current = null;
      }
    };
  }, []);

  const value = useMemo<SyncroContextValue>(
    () => ({
      registry,
      directoryClient,
      hubClientRef,
      tokenLeaseRef,
    }),
    [registry, directoryClient],
  );

  return (
    <SyncroContext.Provider value={value}>{children}</SyncroContext.Provider>
  );
}

export function useSyncroContext(): SyncroContextValue {
  const ctx = useContext(SyncroContext);
  if (!ctx) {
    throw new Error("useSyncroContext must be used within SyncroProvider");
  }
  return ctx;
}
