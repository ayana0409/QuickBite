import { create } from "zustand";
import { getMyProfile, type WalletStatusValue } from "@/src/lib/api/identity";

const WALLET_CACHE_TTL_MS = 30_000;

interface FetchWalletOptions {
  force?: boolean;
  ownerKey?: string | null;
}

interface WalletState {
  creditBalance: number | null;
  pointBalance: number | null;
  walletStatus: WalletStatusValue | null;
  ownerKey: string | null;
  isLoading: boolean;
  error: string | null;
  lastFetchedAt: number | null;
  fetchWallet: (options?: FetchWalletOptions) => Promise<void>;
  refreshWallet: () => Promise<void>;
  resetWallet: () => void;
}

const initialState = {
  creditBalance: null as number | null,
  pointBalance: null as number | null,
  walletStatus: null as WalletStatusValue | null,
  ownerKey: null as string | null,
  isLoading: false,
  error: null as string | null,
  lastFetchedAt: null as number | null,
};

/**
 * Lightweight Zustand store caching the authenticated customer's wallet balance
 * and loyalty points with a short TTL and deduplicated in-flight requests.
 */
export const useWalletStore = create<WalletState>((set, get) => ({
  ...initialState,

  fetchWallet: async (options = {}) => {
    const { force = false, ownerKey } = options;
    const state = get();
    const resolvedOwner = ownerKey !== undefined ? ownerKey : state.ownerKey;
    const isAccountChanged =
      Boolean(resolvedOwner) &&
      Boolean(state.ownerKey) &&
      resolvedOwner !== state.ownerKey;

    if (isAccountChanged) {
      set({ ...initialState, ownerKey: resolvedOwner });
    } else if (state.isLoading) {
      return;
    }

    const latest = get();
    const now = Date.now();
    const isFresh =
      !force &&
      !isAccountChanged &&
      latest.lastFetchedAt !== null &&
      latest.creditBalance !== null &&
      now - latest.lastFetchedAt < WALLET_CACHE_TTL_MS;

    if (isFresh) {
      return;
    }

    set({
      isLoading: true,
      error: null,
      ownerKey: resolvedOwner ?? latest.ownerKey,
    });

    try {
      const profile = await getMyProfile();
      set({
        creditBalance: typeof profile?.creditBalance === "number" ? profile.creditBalance : 0,
        pointBalance: typeof profile?.pointBalance === "number" ? profile.pointBalance : 0,
        walletStatus: profile?.walletStatus ?? 1,
        ownerKey: resolvedOwner ?? profile?.id ?? profile?.email ?? get().ownerKey,
        isLoading: false,
        error: null,
        lastFetchedAt: Date.now(),
      });
    } catch (err: unknown) {
      const message =
        err instanceof Error && err.message
          ? err.message
          : "Không thể tải số dư ví";
      set({
        isLoading: false,
        error: message,
      });
    }
  },

  refreshWallet: async () => {
    await get().fetchWallet({ force: true });
  },

  resetWallet: () => {
    set({ ...initialState });
  },
}));
