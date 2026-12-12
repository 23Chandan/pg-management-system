const { getAllowedAppOrigin, normalizeOrigin } = require('../services/appUrl');

const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS']);

function csrfOriginCheck(req, res, next) {
    if (SAFE_METHODS.has(req.method)) {
        return next();
    }

    const originHeader = req.get('Origin');
    const refererHeader = req.get('Referer');
    const secFetchSite = String(req.get('Sec-Fetch-Site') || '').trim().toLowerCase();

    let expectedOrigin = null;
    try {
        expectedOrigin = getAllowedAppOrigin(req);
    } catch (err) {
        console.error('CSRF origin configuration error:', err.message);
        return rejectCsrf(req, res, 'Server origin configuration is invalid.', {
            expectedOrigin: '(invalid-config)',
            originHeader,
            refererHeader,
            secFetchSite
        });
    }

    const details = {
        expectedOrigin,
        originHeader,
        refererHeader,
        secFetchSite
    };

    if (secFetchSite === 'cross-site') {
        return rejectCsrf(req, res, 'Cross-site state-changing requests are forbidden (Sec-Fetch-Site: cross-site).', details);
    }

    const trimmedOrigin = String(originHeader || '').trim();
    const hasUsableOrigin = trimmedOrigin.length > 0 && trimmedOrigin.toLowerCase() !== 'null';

    if (hasUsableOrigin) {
        const actualOrigin = normalizeOrigin(trimmedOrigin);
        if (!actualOrigin) {
            return rejectCsrf(req, res, 'Invalid Origin header.', details);
        }
        if (actualOrigin !== expectedOrigin) {
            return rejectCsrf(req, res, `Origin mismatch: expected ${expectedOrigin}, received ${actualOrigin}.`, details);
        }
        return next();
    }

    // Fall back to Referer when Origin is absent or literally "null"
    const trimmedReferer = String(refererHeader || '').trim();
    if (trimmedReferer) {
        const refererOrigin = normalizeOrigin(trimmedReferer);
        if (!refererOrigin) {
            return rejectCsrf(req, res, 'Invalid Referer header.', details);
        }
        if (refererOrigin !== expectedOrigin) {
            return rejectCsrf(req, res, `Referer origin mismatch: expected ${expectedOrigin}, received ${refererOrigin}.`, details);
        }
        return next();
    }

    if (secFetchSite === 'same-origin' || secFetchSite === 'none') {
        return next();
    }

    if (process.env.NODE_ENV === 'production') {
        return rejectCsrf(req, res, 'Missing usable Origin and Referer headers on state-changing request.', details);
    }

    return next();
}

function rejectCsrf(req, res, reason, details = {}) {
    console.warn(
        `[CSRF 403] ${req.method} ${req.originalUrl || req.url}: ${reason} | ` +
        `expectedOrigin=${details.expectedOrigin || '(none)'} ` +
        `receivedOrigin=${details.originHeader ?? '(missing)'} ` +
        `receivedReferer=${details.refererHeader ?? '(missing)'} ` +
        `secFetchSite=${details.secFetchSite || '(missing)'} ` +
        `host=${req.get('Host') || '(missing)'} ` +
        `protocol=${req.protocol} secure=${req.secure}`
    );

    if (req.headers.accept?.includes('application/json') || req.xhr) {
        return res.status(403).json({ message: 'Forbidden: CSRF/Origin verification failed.' });
    }
    return res.status(403).render('error', {
        title: 'Forbidden',
        statusCode: 403,
        message: process.env.NODE_ENV === 'production'
            ? 'Your request could not be verified. Please refresh the page and try again.'
            : reason
    });
}

module.exports = { csrfOriginCheck };
