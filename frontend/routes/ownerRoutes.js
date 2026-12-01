const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { requireAuth, requireRole } = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');

const router = express.Router();

function normalizeIdArray(val) {
    if (!val) return [];
    const arr = Array.isArray(val) ? val : [val];
    return arr.map(Number).filter(n => Number.isInteger(n) && n > 0);
}

router.use(requireAuth, requireRole('PgOwner'));

router.get('/', async (req, res) => {
    const propertyId = req.query.propertyId ? Number(req.query.propertyId) : null;
    const bedStatus = req.query.status || '';
    const activeTab = req.query.tab || 'bedmap';
    const api = createApiClient(req.authToken);

    try {
        const [
            propertiesRes,
            occupancyRes,
            managersRes,
            guestsRes,
            bookingsRes,
            invoicesRes,
            communicationsRes
        ] = await Promise.all([
            api.get('/api/properties'),
            api.get('/api/rooms/occupancy', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(bedStatus ? { status: bedStatus } : {})
                }
            }),
            api.get('/api/users', { params: { role: 'PgManager' } }),
            api.get('/api/guests', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/bookings', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/invoices', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/communications', { params: propertyId ? { propertyId } : {} })
        ]);

        return res.render('owner/dashboard', {
            title: 'Owner Dashboard',
            activeTab,
            properties: propertiesRes.data,
            occupancy: occupancyRes.data,
            managers: managersRes.data,
            guests: guestsRes.data,
            bookings: bookingsRes.data,
            invoices: invoicesRes.data,
            communications: communicationsRes.data,
            filters: { propertyId, status: bedStatus },
            returnTo: `/owner?tab=${encodeURIComponent(activeTab)}${propertyId ? `&propertyId=${propertyId}` : ''}${bedStatus ? `&status=${encodeURIComponent(bedStatus)}` : ''}`
        });
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to load Owner dashboard.'));
        return res.render('owner/dashboard', {
            title: 'Owner Dashboard',
            activeTab,
            properties: [],
            occupancy: {
                summary: { totalRooms: 0, totalBeds: 0, availableBeds: 0, reservedBeds: 0, occupiedBeds: 0, maintenanceBeds: 0, occupancyRatePercent: 0 },
                rooms: []
            },
            managers: [],
            guests: [],
            bookings: [],
            invoices: [],
            communications: [],
            filters: { propertyId, status: bedStatus },
            returnTo: '/owner'
        });
    }
});

router.post('/properties', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.post('/api/properties', {
            name: req.body.name,
            address: req.body.address,
            city: req.body.city,
            gstin: req.body.gstin || null,
            razorpayKeyId: req.body.razorpayKeyId || null,
            razorpayKeySecret: req.body.razorpayKeySecret || null
        });
        setFlash(res, 'success', `Property "${req.body.name}" added.`);
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to create property.'));
    }
    return res.redirect('/owner?tab=properties');
});

router.post('/managers', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.post('/api/users', {
            fullName: req.body.fullName,
            email: req.body.email,
            phone: req.body.phone,
            password: req.body.password,
            role: 'PgManager',
            propertyIds: normalizeIdArray(req.body.propertyIds)
        });
        setFlash(res, 'success', `Manager "${req.body.fullName}" created and assigned.`);
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to create manager.'));
    }
    return res.redirect('/owner?tab=team');
});

router.post('/managers/:id/properties', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.put(`/api/users/${req.params.id}/properties`, {
            propertyIds: normalizeIdArray(req.body.propertyIds)
        });
        setFlash(res, 'success', 'Manager property access updated.');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to update manager assignments.'));
    }
    return res.redirect('/owner?tab=team');
});

router.post('/users/:id/status', async (req, res) => {
    const api = createApiClient(req.authToken);
    try {
        await api.patch(`/api/users/${req.params.id}/status`, {
            isActive: req.body.isActive === 'true'
        });
        setFlash(res, 'success', 'Account status updated.');
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to update account status.'));
    }
    return res.redirect('/owner?tab=team');
});

module.exports = router;
