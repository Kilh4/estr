// Where the app runs (P0-5). In a browser the API is the same origin and the session is the HttpOnly cookie (plus the CSRF
// token). Inside the Android app (Capacitor) there is no same origin and no cookie: the app signs in as a "device", gets a bearer
// token, and calls the API through Capacitor's native HTTP (CapacitorHttp, part of @capacitor/core), which is not subject to CORS.
//
// The device token is kept in memory only for now: it is never written to localStorage, sessionStorage or a file, so closing the
// app signs the user out. Keeping it across restarts needs the Android Keystore (a secure-storage plugin, TD-020), which waits for
// the owner's approval of that package.
interface CapacitorGlobal { isNativePlatform?: () => boolean }

export const isNative: boolean =
  typeof window !== 'undefined' && (window as unknown as { Capacitor?: CapacitorGlobal }).Capacitor?.isNativePlatform?.() === true;

// Debug builds talk to the development machine as the Android emulator sees it (10.0.2.2, the only cleartext host the debug
// network-security config allows), on the port deploy/e2e-android.sh publishes. A release build needs the HTTPS address of the
// customer's server here before it can be shipped (recorded in the tech-debt register).
export const nativeApiBase = 'http://10.0.2.2:18090';

export const apiBase: string = isNative ? nativeApiBase : '';
