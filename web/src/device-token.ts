// Where the Android app keeps its device-session token between launches (P0-5, TD-020): the Android Keystore, through
// @aparajita/capacitor-secure-storage 8.0.1 (mobile/package.json; vetted 2026-12-03: MIT, no install scripts, AES/GCM key in
// AndroidKeyStore). Owner rule: this store holds the device-session token and nothing else: never a password or another secret.
//
// The plugin is reached through the Capacitor bridge (window.Capacitor.Plugins.SecureStorage), so the web build itself carries no
// plugin package. A store that cannot be read (empty, or a Keystore entry the system can no longer decrypt, e.g. after the device's
// lock screen was reset) is treated as "no token": the app shows sign-in, and the broken entry is removed.

export interface TokenStore {
  read(): Promise<string | null>;
  write(token: string): Promise<void>;
  clear(): Promise<void>;
}

/** The single key, under the plugin's prefix convention. */
export const deviceTokenKey = 'estr.device-session-token';

interface SecureStoragePlugin {
  internalGetItem(options: { prefixedKey: string; sync?: boolean }): Promise<{ data: string | null }>;
  internalSetItem(options: { prefixedKey: string; data: string; sync?: boolean }): Promise<void>;
  internalRemoveItem(options: { prefixedKey: string; sync?: boolean }): Promise<{ success: boolean }>;
}

/** The Keystore-backed store, given the bridge's plugin object (tests pass a fake). */
export function keystoreTokenStore(plugin: SecureStoragePlugin): TokenStore {
  return {
    async read() {
      try {
        const { data } = await plugin.internalGetItem({ prefixedKey: deviceTokenKey });
        return typeof data === 'string' && data.length > 0 ? data : null;
      } catch {
        // Unreadable (corrupt or invalidated key): forget it and sign in again.
        try { await plugin.internalRemoveItem({ prefixedKey: deviceTokenKey }); } catch { /* nothing more to do */ }
        return null;
      }
    },
    async write(token: string) {
      await plugin.internalSetItem({ prefixedKey: deviceTokenKey, data: token });
    },
    async clear() {
      try { await plugin.internalRemoveItem({ prefixedKey: deviceTokenKey }); } catch { /* already gone or unreadable */ }
    },
  };
}

/** For browsers (never used: the browser session is the HttpOnly cookie) and as a safe fallback when the plugin is missing. */
export function memoryTokenStore(): TokenStore {
  let token: string | null = null;
  return {
    async read() { return token; },
    async write(value: string) { token = value; },
    async clear() { token = null; },
  };
}

/** The store the running app uses. */
export function defaultTokenStore(): TokenStore {
  const plugin = typeof window === 'undefined' ? undefined
    : (window as unknown as { Capacitor?: { Plugins?: { SecureStorage?: SecureStoragePlugin } } }).Capacitor?.Plugins?.SecureStorage;
  return plugin ? keystoreTokenStore(plugin) : memoryTokenStore();
}
