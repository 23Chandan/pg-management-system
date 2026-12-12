function stripTrailingSlashes(value) {
    return String(value || '').trim().replace(/\/+$/, '');
}

function normalizeOrigin(rawUrl) {
    const trimmed = stripTrailingSlashes(rawUrl);
    if (!trimmed || trimmed.toLowerCase() === 'null') {
        return null;
    }

    try {
        return new URL(trimmed).origin.toLowerCase().replace(/\/+$/, '');
    } catch {
        return null;
    }
}

function getConfiguredBaseUrl() {
    const explicit = stripTrailingSlashes(process.env.APP_BASE_URL);
    if (explicit) {
        return explicit;
    }

    return stripTrailingSlashes(process.env.RENDER_EXTERNAL_URL);
}

function resolveFrontendBaseUrl(req) {
    const configured = getConfiguredBaseUrl();
    if (configured) {
        return configured;
    }

    if (process.env.NODE_ENV === 'production') {
        throw new Error('APP_BASE_URL (or RENDER_EXTERNAL_URL on Render) must be configured in production.');
    }

    return `${req.protocol}://${req.get('host')}`;
}

function getAllowedAppOrigin(req) {
    const configured = getConfiguredBaseUrl();
    if (configured) {
        const normalized = normalizeOrigin(configured);
        if (normalized) {
            return normalized;
        }
        if (process.env.NODE_ENV === 'production') {
            throw new Error('APP_BASE_URL must be a valid absolute URL.');
        }
    }

    if (process.env.NODE_ENV === 'production') {
        throw new Error('APP_BASE_URL (or RENDER_EXTERNAL_URL on Render) must be configured in production.');
    }

    return normalizeOrigin(`${req.protocol}://${req.get('host')}`) || `${req.protocol}://${req.get('host')}`;
}

module.exports = {
    stripTrailingSlashes,
    normalizeOrigin,
    getConfiguredBaseUrl,
    resolveFrontendBaseUrl,
    getAllowedAppOrigin
};
