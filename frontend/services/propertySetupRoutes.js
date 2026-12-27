const { createApiClient, extractApiError } = require('./apiClient');
const { handleApiUnauthorized } = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');

function normalizeIdArray(val) {
    if (!val) return [];
    const arr = Array.isArray(val) ? val : [val];
    return arr.map(Number).filter((n) => Number.isInteger(n) && n > 0);
}

function normalizeStringArray(val) {
    if (!val) return [];
    const arr = Array.isArray(val) ? val : [val];
    return arr.map((s) => String(s || '').trim()).filter(Boolean);
}

function parseNullableNumber(val) {
    if (val === undefined || val === null || String(val).trim() === '') return null;
    const n = Number(val);
    return Number.isFinite(n) ? n : null;
}

function parseNewPhotosJson(raw) {
    if (!raw || String(raw).trim() === '') return [];
    try {
        const parsed = JSON.parse(String(raw));
        if (!Array.isArray(parsed)) return [];
        return parsed
            .filter((item) => item && typeof item.base64DataUrl === 'string' && item.base64DataUrl.trim())
            .slice(0, 10)
            .map((item) => ({
                base64DataUrl: item.base64DataUrl.trim(),
                fileName: item.fileName ? String(item.fileName).trim() : null
            }));
    } catch {
        return [];
    }
}

function buildPropertyPayload(body, extra = {}) {
    const street = String(body.street || '').trim();
    const city = String(body.city || '').trim();
    const state = String(body.state || '').trim();
    const pincode = String(body.pincode || '').trim();

    let formattedAddress = String(body.address || '').trim();
    if (street || state || pincode) {
        const baseParts = [street, city, state].filter(Boolean).join(', ');
        formattedAddress = pincode ? (baseParts ? `${baseParts} - ${pincode}` : pincode) : baseParts;
    }

    return {
        ...extra,
        name: body.name,
        pgType: body.pgType || 'Boys',
        address: formattedAddress,
        city,
        latitude: null,
        longitude: null,
        gstin: body.gstin || null,
        razorpayKeyId: body.razorpayKeyId || null,
        razorpayKeySecret: body.razorpayKeySecret || null,
        razorpayWebhookSecret: body.razorpayWebhookSecret || null,
        cashfreeAppId: body.cashfreeAppId || null,
        cashfreeSecretKey: body.cashfreeSecretKey || null,
        cashfreeWebhookSecret: body.cashfreeWebhookSecret || null,
        houseRules: body.houseRules || null,
        propertyCode: body.propertyCode || null,
        amenityIds: normalizeIdArray(body.amenityIds),
        customAmenities: normalizeStringArray(body.customAmenities),
        keepImageIds: normalizeIdArray(body.keepImageIds),
        newPhotos: parseNewPhotosJson(body.newPhotosJson)
    };
}

function attachPropertySetupRoutes(router, { basePath, isAdmin = false }) {
    router.get('/properties/new', async (req, res) => {
        const api = createApiClient(req.authToken, req.selectedOwnerId);
        try {
            const requests = [
                api.get('/api/properties'),
                api.get('/api/amenities')
            ];
            if (isAdmin) {
                requests.push(api.get('/api/users', { params: { role: 'PgOwner' } }));
            }
            const results = await Promise.all(requests);
            return res.render('owner/property-setup', {
                title: 'New Property Setup',
                activeTab: 'properties',
                basePath,
                mode: 'create',
                property: null,
                properties: results[0].data || [],
                amenities: results[1].data || [],
                owners: isAdmin ? (results[2]?.data || []) : [],
                selectedOwnerId: req.selectedOwnerId || null,
                googleMapsApiKey: process.env.GOOGLE_MAPS_API_KEY || ''
            });
        } catch (err) {
            if (handleApiUnauthorized(err, req, res)) return;
            setFlash(res, 'danger', extractApiError(err, 'Failed to load property setup form.'));
            return res.redirect(`${basePath}?tab=properties`);
        }
    });

    router.get('/properties/:id/edit', async (req, res) => {
        const api = createApiClient(req.authToken, req.selectedOwnerId);
        try {
            const [propertiesRes, propRes, amenitiesRes] = await Promise.all([
                api.get('/api/properties'),
                api.get(`/api/properties/${req.params.id}`),
                api.get('/api/amenities')
            ]);
            return res.render('owner/property-setup', {
                title: `Edit ${propRes.data.name}`,
                activeTab: 'properties',
                basePath,
                mode: 'edit',
                property: propRes.data,
                properties: propertiesRes.data || [],
                amenities: amenitiesRes.data || [],
                owners: [],
                selectedOwnerId: req.selectedOwnerId || null,
                googleMapsApiKey: process.env.GOOGLE_MAPS_API_KEY || ''
            });
        } catch (err) {
            if (handleApiUnauthorized(err, req, res)) return;
            setFlash(res, 'danger', extractApiError(err, 'Property not found or inaccessible.'));
            return res.redirect(`${basePath}?tab=properties`);
        }
    });

    router.get('/properties/:id/layout', async (req, res) => {
        const api = createApiClient(req.authToken, req.selectedOwnerId);
        try {
            const [propertiesRes, layoutRes] = await Promise.all([
                api.get('/api/properties'),
                api.get(`/api/properties/${req.params.id}/layout`)
            ]);
            return res.render('owner/property-layout', {
                title: `${layoutRes.data.property.name} — Floors & Units`,
                activeTab: 'properties',
                basePath,
                properties: propertiesRes.data || [],
                layout: layoutRes.data,
                filters: { propertyId: Number(req.params.id) }
            });
        } catch (err) {
            if (handleApiUnauthorized(err, req, res)) return;
            setFlash(res, 'danger', extractApiError(err, 'Failed to load floor & room layout.'));
            return res.redirect(`${basePath}?tab=properties`);
        }
    });

    router.post('/properties', async (req, res) => {
        const api = createApiClient(req.authToken, req.selectedOwnerId);
        try {
            const extra = isAdmin
                ? { ownerId: req.body.ownerId ? Number(req.body.ownerId) : req.selectedOwnerId }
                : {};
            const { data } = await api.post('/api/properties', buildPropertyPayload(req.body, extra));
            setFlash(res, 'success', `Property "${data.name}" saved.`);
            if (req.body.nextAction === 'layout') {
                return res.redirect(`${basePath}/properties/${data.id}/layout`);
            }
        } catch (err) {
            if (handleApiUnauthorized(err, req, res)) return;
            setFlash(res, 'danger', extractApiError(err, 'Failed to create property.'));
        }
        return res.redirect(`${basePath}?tab=properties`);
    });

    router.post('/properties/:id', async (req, res) => {
        const api = createApiClient(req.authToken, req.selectedOwnerId);
        try {
            const { data } = await api.put(`/api/properties/${req.params.id}`, buildPropertyPayload(req.body));
            setFlash(res, 'success', `Property "${data.name}" updated.`);
            if (req.body.nextAction === 'layout') {
                return res.redirect(`${basePath}/properties/${data.id}/layout`);
            }
        } catch (err) {
            if (handleApiUnauthorized(err, req, res)) return;
            setFlash(res, 'danger', extractApiError(err, 'Failed to update property.'));
            return res.redirect(`${basePath}/properties/${req.params.id}/edit`);
        }
        return res.redirect(`${basePath}?tab=properties`);
    });
}

module.exports = { attachPropertySetupRoutes };
