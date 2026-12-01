function resolveCookieConfig() {
    const isProduction = process.env.NODE_ENV === 'production';
    const explicitSecure = process.env.COOKIE_SECURE;
    const requestedSameSite = (process.env.COOKIE_SAMESITE || 'lax').trim().toLowerCase();
    const allowedSameSite = new Set(['lax', 'strict', 'none']);
    let sameSite = allowedSameSite.has(requestedSameSite) ? requestedSameSite : 'lax';

    let secure = explicitSecure !== undefined && explicitSecure !== ''
        ? explicitSecure === 'true'
        : isProduction;

    // Browsers reject SameSite=None cookies unless Secure=true over HTTPS.
    if (sameSite === 'none' && !secure) {
        if (isProduction) {
            secure = true;
        } else {
            sameSite = 'lax';
        }
    }

    return { secure, sameSite };
}

function cookieOptions(maxAgeMs = 8 * 60 * 60 * 1000) {
    const { secure, sameSite } = resolveCookieConfig();
    return {
        httpOnly: true,
        sameSite,
        secure,
        path: '/',
        maxAge: maxAgeMs
    };
}

function clearCookieOptions() {
    const { secure, sameSite } = resolveCookieConfig();
    return {
        httpOnly: true,
        sameSite,
        secure,
        path: '/'
    };
}

module.exports = {
    resolveCookieConfig,
    cookieOptions,
    clearCookieOptions
};
