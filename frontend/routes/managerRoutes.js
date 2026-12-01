const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { requireAuth, requireRole } = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');

const router = express.Router();

router.use(requireAuth, requireRole('PgManager'));

router.get('/', async (req, res) => {
    const propertyId = req.query.propertyId ? Number(req.query.propertyId) : null;
    const bedStatus = req.query.status || '';
    const activeTab = req.query.tab || 'bedmap';
    const api = createApiClient(req.authToken);

    try {
        const [
            propertiesRes,
            occupancyRes,
            bookingsRes,
            guestsRes,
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
            api.get('/api/bookings', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/guests', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/invoices', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/communications', { params: propertyId ? { propertyId } : {} })
        ]);

        return res.render('manager/dashboard', {
            title: 'Manager Operations',
            activeTab,
            properties: propertiesRes.data,
            occupancy: occupancyRes.data,
            bookings: bookingsRes.data,
            guests: guestsRes.data,
            invoices: invoicesRes.data,
            communications: communicationsRes.data,
            filters: { propertyId, status: bedStatus },
            returnTo: `/manager?tab=${encodeURIComponent(activeTab)}${propertyId ? `&propertyId=${propertyId}` : ''}${bedStatus ? `&status=${encodeURIComponent(bedStatus)}` : ''}`
        });
    } catch (err) {
        setFlash(res, 'danger', extractApiError(err, 'Failed to load Manager dashboard.'));
        return res.render('manager/dashboard', {
            title: 'Manager Operations',
            activeTab,
            properties: [],
            occupancy: {
                summary: { totalRooms: 0, totalBeds: 0, availableBeds: 0, reservedBeds: 0, occupiedBeds: 0, maintenanceBeds: 0, occupancyRatePercent: 0 },
                rooms: []
            },
            bookings: [],
            guests: [],
            invoices: [],
            communications: [],
            filters: { propertyId, status: bedStatus },
            returnTo: '/manager'
        });
    }
});

module.exports = router;
