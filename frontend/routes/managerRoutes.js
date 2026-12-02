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
    const payStatus = req.query.payStatus || '';
    const payMode = req.query.payMode || '';
    const payType = req.query.payType || '';
    const api = createApiClient(req.authToken);

    try {
        const [
            propertiesRes,
            occupancyRes,
            bookingsRes,
            guestsRes,
            invoicesRes,
            communicationsRes,
            onboardingPaymentsRes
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
            api.get('/api/communications', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/onboarding-payments', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(payStatus ? { status: payStatus } : {}),
                    ...(payMode ? { mode: payMode } : {}),
                    ...(payType ? { type: payType } : {})
                }
            })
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
            onboardingPayments: onboardingPaymentsRes.data,
            filters: { propertyId, status: bedStatus, payStatus, payMode, payType },
            returnTo: `/manager?tab=${encodeURIComponent(activeTab)}${propertyId ? `&propertyId=${propertyId}` : ''}${bedStatus ? `&status=${encodeURIComponent(bedStatus)}` : ''}${payStatus ? `&payStatus=${encodeURIComponent(payStatus)}` : ''}${payMode ? `&payMode=${encodeURIComponent(payMode)}` : ''}${payType ? `&payType=${encodeURIComponent(payType)}` : ''}`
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
            onboardingPayments: [],
            filters: { propertyId, status: bedStatus, payStatus, payMode, payType },
            returnTo: '/manager'
        });
    }
});

module.exports = router;
