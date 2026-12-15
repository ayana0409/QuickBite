import { NextAuthOptions } from "next-auth";
import CredentialsProvider from "next-auth/providers/credentials";

const identityUrl = process.env.OIDC_ISSUER || process.env.NEXT_PUBLIC_IDENTITY_URL || "https://quick-bite-identity.onrender.com";

export function parseJwt(token: string) {
  try {
    const base64Url = token.split(".")[1];
    if (!base64Url) return null;
    const base64 = base64Url.replace(/-/g, "+").replace(/_/g, "/");
    const jsonPayload = Buffer.from(base64, "base64").toString("utf-8");
    return JSON.parse(jsonPayload);
  } catch {
    return null;
  }
}

function getTokenExpiryMs(accessToken?: string, expiresInSeconds?: number): number {
  const claims = accessToken ? parseJwt(accessToken) : null;
  if (claims && typeof claims.exp === "number") {
    return claims.exp * 1000;
  }
  const ttlSeconds = typeof expiresInSeconds === "number" && expiresInSeconds > 0 ? expiresInSeconds : 3600;
  return Date.now() + ttlSeconds * 1000;
}

async function refreshAccessToken(token: any) {
  if (!token?.refreshToken) {
    return {
      ...token,
      error: "RefreshAccessTokenError",
    };
  }

  try {
    const body = new URLSearchParams();
    body.append("grant_type", "refresh_token");
    body.append("client_id", process.env.OIDC_CLIENT_ID || "quickbite_web");
    body.append("client_secret", process.env.OIDC_CLIENT_SECRET || "1q2w3e*");
    body.append("refresh_token", String(token.refreshToken));

    const res = await fetch(`${identityUrl}/connect/token`, {
      method: "POST",
      headers: {
        "Content-Type": "application/x-www-form-urlencoded",
      },
      body: body.toString(),
    });

    if (!res.ok) {
      const errBody = await res.text().catch(() => "");
      console.warn("⚠️ [NextAuth Refresh] Token refresh failed:", res.status, errBody);
      return {
        ...token,
        error: "RefreshAccessTokenError",
      };
    }

    const refreshed = await res.json();
    if (!refreshed?.access_token) {
      return {
        ...token,
        error: "RefreshAccessTokenError",
      };
    }

    return {
      ...token,
      accessToken: refreshed.access_token,
      idToken: refreshed.id_token ?? token.idToken,
      refreshToken: refreshed.refresh_token ?? token.refreshToken,
      accessTokenExpires: getTokenExpiryMs(refreshed.access_token, refreshed.expires_in),
      error: undefined,
    };
  } catch (err: any) {
    console.error("❌ [NextAuth Refresh] Error refreshing access token:", err?.message || err);
    return {
      ...token,
      error: "RefreshAccessTokenError",
    };
  }
}

export const authOptions: NextAuthOptions = {
  providers: [
    // 1. Password Credentials Provider (Directly authenticates with Identity Service /connect/token)
    CredentialsProvider({
      id: "credentials",
      name: "QuickBite Account",
      credentials: {
        username: { label: "Username / Email", type: "text", placeholder: "admin / merchant / your email" },
        password: { label: "Password", type: "password" },
      },
      async authorize(credentials) {
        if (!credentials?.username || !credentials?.password) {
          throw new Error("Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu");
        }

        const params = new URLSearchParams();
        params.append("grant_type", "password");
        params.append("client_id", process.env.OIDC_CLIENT_ID || "quickbite_web");
        params.append("client_secret", process.env.OIDC_CLIENT_SECRET || "1q2w3e*");
        params.append("scope", "openid profile email phone roles Identity offline_access");
        params.append("username", credentials.username.trim());
        params.append("password", credentials.password);

        try {
          const res = await fetch(`${identityUrl}/connect/token`, {
            method: "POST",
            headers: {
              "Content-Type": "application/x-www-form-urlencoded",
            },
            body: params.toString(),
          });

          if (!res.ok) {
            const err = await res.json().catch(() => ({}));
            throw new Error(
              err.error_description || "Đăng nhập thất bại. Kiểm tra lại thông tin tài khoản!"
            );
          }

          const tokenData = await res.json();
          console.log("🔑 [NextAuth Credentials] Token received from /connect/token. Has access_token:", !!tokenData?.access_token);
          const claims =
            parseJwt(tokenData.access_token) || parseJwt(tokenData.id_token) || {};

          const rawRoles = claims.role || claims.roles;
          const roles = Array.isArray(rawRoles)
            ? rawRoles
            : rawRoles
            ? [rawRoles]
            : ["Customer"];

          const username =
            claims.preferred_username || claims.given_name || claims.sub || credentials.username;
          const fullName = claims.name || claims.given_name || username;

          return {
            id: claims.sub || "user-id",
            name: fullName,
            email: claims.email || `${username}@quickbite.internal`,
            role: roles[0] || "Customer",
            roles: roles,
            accessToken: tokenData.access_token,
            idToken: tokenData.id_token,
            refreshToken: tokenData.refresh_token,
            accessTokenExpires: getTokenExpiryMs(tokenData.access_token, tokenData.expires_in),
            provider: "credentials",
            isGoogle: false,
          };
        } catch (e: any) {
          console.error("❌ [NextAuth Credentials Error]:", e.message);
          throw new Error(e.message || "Không thể kết nối đến Identity Service");
        }
      },
    }),

    // 2. Google OAuth Token Provider (Bridge ABP Backend JWT into NextAuth session)
    CredentialsProvider({
      id: "google-token",
      name: "Google QuickBite Account",
      credentials: {
        accessToken: { label: "Access Token", type: "text" },
        idToken: { label: "ID Token", type: "text" },
        refreshToken: { label: "Refresh Token", type: "text" },
      },
      async authorize(credentials) {
        if (!credentials?.accessToken) {
          throw new Error("Missing access token from authentication service");
        }

        try {
          const claims =
            parseJwt(credentials.accessToken) ||
            (credentials.idToken ? parseJwt(credentials.idToken) : null) ||
            {};

          const rawRoles = claims.role || claims.roles;
          const roles = Array.isArray(rawRoles)
            ? rawRoles
            : rawRoles
            ? [rawRoles]
            : ["Customer"];

          const username =
            claims.preferred_username || claims.given_name || claims.sub || "google-user";
          const fullName = claims.name || claims.given_name || username;

          return {
            id: claims.sub || "user-id",
            name: fullName,
            email: claims.email || `${username}@quickbite.internal`,
            role: roles[0] || "Customer",
            roles: roles,
            accessToken: credentials.accessToken,
            idToken: credentials.idToken,
            refreshToken: credentials.refreshToken,
            accessTokenExpires: getTokenExpiryMs(credentials.accessToken),
            provider: "google",
            isGoogle: true,
          };
        } catch (e: any) {
          console.error("❌ [NextAuth Google Token Error]:", e.message);
          throw new Error(e.message || "Failed to process token claims");
        }
      },
    }),

    // 3. OpenID Connect OAuth Provider (SSO)
    {
      id: "oidc",
      name: "QuickBite SSO",
      type: "oauth",
      issuer: identityUrl.endsWith("/") ? identityUrl : `${identityUrl}/`,
      authorization: {
        url: `${identityUrl}/connect/authorize`,
        params: {
          scope: "openid email profile roles Identity offline_access",
          response_type: "code",
        },
      },
      token: {
        url: `${identityUrl}/connect/token`,
        async request({ provider, params, checks }: any) {
          const body = new URLSearchParams();
          body.append("grant_type", "authorization_code");
          body.append("client_id", (provider.clientId as string) || "quickbite_web");
          body.append("client_secret", (provider.clientSecret as string) || "1q2w3e*");
          body.append("code", params.code);
          body.append("redirect_uri", provider.callbackUrl);
          if (checks?.code_verifier) {
            body.append("code_verifier", checks.code_verifier);
          }

          console.log("🔄 [NextAuth SSO] Exchanging authorization code at:", `${identityUrl}/connect/token`);
          const res = await fetch(`${identityUrl}/connect/token`, {
            method: "POST",
            headers: {
              "Content-Type": "application/x-www-form-urlencoded",
            },
            body: body.toString(),
          });

          if (!res.ok) {
            const err = await res.json().catch(() => ({}));
            console.error("❌ [NextAuth SSO Token Error]:", err);
            throw new Error(err.error_description || err.error || "Không thể xác thực mã đăng nhập SSO");
          }

          const tokens = await res.json();
          console.log("✅ [NextAuth SSO] Token exchange successful. Has access_token:", !!tokens?.access_token);
          return { tokens };
        },
      },
      userinfo: {
        url: `${identityUrl}/connect/userinfo`,
        async request({ tokens }: any) {
          const claims =
            (tokens.id_token ? parseJwt(tokens.id_token) : null) ||
            (tokens.access_token ? parseJwt(tokens.access_token) : null) ||
            {};
          console.log("👤 [NextAuth SSO] Extracted claims for user:", claims.sub || claims.email);
          return claims;
        },
      },
      jwks_endpoint: `${identityUrl}/.well-known/jwks`,
      client: {
        token_endpoint_auth_method: "client_secret_post",
      },
      clientId: process.env.OIDC_CLIENT_ID || "quickbite_web",
      clientSecret: process.env.OIDC_CLIENT_SECRET || "1q2w3e*",
      idToken: false,
      checks: ["pkce", "state"],
      profile(profile: any, tokens: any) {
        const claims = (profile && (profile.sub || profile.email))
          ? profile
          : (tokens?.id_token ? parseJwt(tokens.id_token) : null) ||
            (tokens?.access_token ? parseJwt(tokens.access_token) : null) ||
            profile ||
            {};

        const rawRoles = claims.role || claims.roles;
        const roles = Array.isArray(rawRoles)
          ? rawRoles
          : rawRoles
          ? [rawRoles]
          : ["Customer"];

        const username =
          claims.preferred_username || claims.given_name || claims.sub || "sso-user";
        const fullName = claims.name || claims.given_name || username;

        return {
          id: (claims.sub || claims.id || "user-id") as string,
          name: fullName,
          email: claims.email || `${username}@quickbite.internal`,
          image: claims.picture || null,
          role: roles[0] || "Customer",
          roles: roles,
          provider: "oidc",
          isGoogle: false,
        };
      },
    },
  ],
  callbacks: {
    async jwt({ token, user, account }) {
      // Credentials provider: accessToken is on the user object returned from authorize()
      if (user) {
        token.id = user.id;
        token.role = user.role;
        token.roles = user.roles;
        token.accessToken = (user as any).accessToken;
        token.idToken = (user as any).idToken;
        token.refreshToken = (user as any).refreshToken;
        token.accessTokenExpires =
          (user as any).accessTokenExpires || getTokenExpiryMs((user as any).accessToken);
        token.provider = (user as any).provider || "credentials";
        token.isGoogle = !!(user as any).isGoogle;
        token.error = undefined;
        console.log("🎫 [JWT Callback] User logged in via provider:", token.provider);
        return token;
      }

      // SSO provider: accessToken comes from account.access_token — only overwrite when it exists.
      if (account && account.access_token) {
        token.accessToken = account.access_token;
        token.idToken = account.id_token;
        token.refreshToken = account.refresh_token;
        token.accessTokenExpires = account.expires_at
          ? account.expires_at * 1000
          : getTokenExpiryMs(account.access_token);
        token.provider = "oidc";
        token.isGoogle = false;
        token.error = undefined;

        // Ensure token has role and id even if user object was partially populated
        if (!token.id && account.providerAccountId) {
          token.id = account.providerAccountId;
        }
        if (!token.roles || (Array.isArray(token.roles) && token.roles.length === 0)) {
          const claims =
            (account.id_token ? parseJwt(account.id_token) : null) ||
            parseJwt(account.access_token) ||
            {};
          const rawRoles = claims.role || claims.roles;
          const roles = Array.isArray(rawRoles)
            ? rawRoles
            : rawRoles
            ? [rawRoles]
            : ["Customer"];
          token.role = roles[0] || "Customer";
          token.roles = roles;
        }
        console.log("🎫 [JWT Callback] SSO Account connected. Token has accessToken:", !!token.accessToken);
        return token;
      }

      // Return existing token if it is still valid for at least 60 seconds
      const expiresAt =
        typeof token.accessTokenExpires === "number" && token.accessTokenExpires > 0
          ? token.accessTokenExpires
          : getTokenExpiryMs(token.accessToken as string | undefined);

      if (Date.now() < expiresAt - 60_000) {
        return token;
      }

      // Access token expired or near expiry: attempt silent refresh
      return refreshAccessToken(token);
    },
    async session({ session, token }) {
      if (session.user) {
        session.user.id = token.id as string;
        session.user.role = token.role as string;
        session.user.roles = token.roles as string[];
        session.user.provider = token.provider as string;
        session.user.isGoogle = !!token.isGoogle;
      }

      session.accessToken = token.accessToken as string;
      session.idToken = token.idToken as string;
      session.error = token.error as string;

      return session;
    },
  },
  pages: {
    signIn: "/",
    error: "/",
  },
  session: {
    strategy: "jwt",
    maxAge: 30 * 24 * 60 * 60, // 30 days
  },
  secret: process.env.NEXTAUTH_SECRET || "quickbite-super-secret-key-for-nextauth-2026-f8a7e3d2",
  debug: true,
};
