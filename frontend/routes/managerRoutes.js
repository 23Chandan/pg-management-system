const express = require('express');
const { createApiClient, extractApiError } = require('../services/apiClient');
const { handleApiUnauthorized, requireAuth, requireRole } = require('../middleware/authMiddleware');
const { setFlash } = require('../middleware/flash');
const { attachGuestDetailRoute } = require('../services/guestDetailRoute');
const { resolveFrontendBaseUrl } = require('../services/appUrl');

const router = express.Router();

router.use(requireAuth, requireRole('PgManager'));
attachGuestDetailRoute(router, { basePath: '/manager', backTab: 'guests' });

router.get('/', async (req, res) => {
    let propertyId = null;
    if (req.query.propertyId !== undefined) {
        const rawProp = String(req.query.propertyId).trim();
        if (!rawProp || rawProp.toLowerCase() === 'all') {
            res.clearCookie('pgms_selected_property_id', { path: '/' });
            propertyId = null;
        } else {
            const parsed = Number(rawProp);
            if (Number.isInteger(parsed) && parsed > 0) {
                res.cookie('pgms_selected_property_id', String(parsed), { path: '/', maxAge: 30 * 24 * 60 * 60 * 1000, sameSite: 'lax' });
                propertyId = parsed;
            }
        }
    } else {
        const cookieProp = Number(req.cookies?.pgms_selected_property_id);
        if (Number.isInteger(cookieProp) && cookieProp > 0) {
            propertyId = cookieProp;
        }
    }
    const bedStatus = req.query.status || '';
    const activeTab = req.query.tab || 'bedmap';
    const payStatus = req.query.payStatus || '';
    const payMode = req.query.payMode || '';
    const payType = req.query.payType || '';
    const ledgerMonth = req.query.ledgerMonth || '';
    const api = createApiClient(req.authToken);

    try {
        const propertiesRes = await api.get('/api/properties');
        const propertiesList = Array.isArray(propertiesRes.data) ? propertiesRes.data : [];

        if (propertiesList.length === 0) {
            if (propertyId) {
                res.clearCookie('pgms_selected_property_id', { path: '/' });
            }
            return res.render('manager/dashboard', {
                title: 'Manager Operations',
                activeTab,
                properties: [],
                selectedPropertyId: null,
                paymentSettings: null,
                paymentSettingsMap: {},
                occupancy: {
                    summary: { totalRooms: 0, totalBeds: 0, availableBeds: 0, reservedBeds: 0, occupiedBeds: 0, maintenanceBeds: 0, occupancyRatePercent: 0 },
                    rooms: []
                },
                bookings: [],
                guests: [],
                invoices: [],
                communications: [],
                onboardingPayments: [],
                expenses: [],
                profitLedger: null,
                electricityReadings: [],
                complaints: [],
                foodMenus: [],
                notices: [],
                pendingApprovals: [],
                pendingVerifications: [],
                onboardingInvites: [],
                acMeterRooms: [],
                acMeterReadings: [],
                filters: { propertyId: null, status: bedStatus, payStatus, payMode, payType, ledgerMonth },
                returnTo: `/manager?tab=${encodeURIComponent(activeTab)}`
            });
        }

        if (propertyId && !propertiesList.some((p) => Number(p.id) === propertyId)) {
            propertyId = Number(propertiesList[0].id);
            res.cookie('pgms_selected_property_id', String(propertyId), { path: '/', maxAge: 30 * 24 * 60 * 60 * 1000, sameSite: 'lax' });
        } else if (!propertyId && activeTab === 'payment-rules') {
            propertyId = Number(propertiesList[0].id);
        }

        const [
            occupancyRes,
            bookingsRes,
            guestsRes,
            invoicesRes,
            communicationsRes,
            onboardingPaymentsRes,
            expensesRes,
            profitLedgerRes,
            electricityRes,
            complaintsRes,
            foodMenusRes,
            noticesRes,
            pendingApprovalsRes,
            pendingVerificationsRes,
            onboardingInvitesRes,
            acMeterRoomsRes,
            acMeterReadingsRes
        ] = await Promise.all([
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
            }),
            api.get('/api/expenses', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(ledgerMonth ? { month: ledgerMonth } : {})
                }
            }),
            api.get('/api/expenses/profit-ledger', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(ledgerMonth ? { month: ledgerMonth } : {})
                }
            }),
            api.get('/api/electricity', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    ...(ledgerMonth ? { billingMonth: ledgerMonth } : {})
                }
            }),
            api.get('/api/complaints', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/food-menus', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/notices', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/invoices/pending-approvals', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/guests/pending-verifications', { params: propertyId ? { propertyId } : {} }),
            api.get('/api/onboarding-invites', {
                params: {
                    ...(propertyId ? { propertyId } : {}),
                    frontendBaseUrl: resolveFrontendBaseUrl(req)
                }
            }).catch(() => ({ data: [] })),
            api.get('/api/ac-meters/rooms', {
                params: propertyId ? { propertyId } : {}
            }).catch(() => ({ data: [] })),
            api.get('/api/ac-meters/readings', {
                params: propertyId ? { propertyId } : {}
            }).catch(() => ({ data: [] }))
        ]);

        const settingsEntries = await Promise.all(
            propertiesList.map(async (p) => {
                try {
                    const r = await api.get(`/api/properties/${p.id}/payment-settings`);
                    return [p.id, r.data];
                } catch {
                    return [p.id, null];
                }
            })
        );
        const paymentSettingsMap = Object.fromEntries(settingsEntries.filter(([, v]) => Boolean(v)));
        const activeSettingsPropId = propertyId || (propertiesList[0] && propertiesList[0].id) || null;
        const paymentSettings = activeSettingsPropId ? (paymentSettingsMap[activeSettingsPropId] || null) : null;

        return res.render('manager/dashboard', {
            title: 'Manager Operations',
            activeTab,
            properties: propertiesList,
            selectedPropertyId: activeSettingsPropId,
            paymentSettings,
            paymentSettingsMap,
            occupancy: occupancyRes.data,
            bookings: bookingsRes.data,
            guests: guestsRes.data,
            invoices: invoicesRes.data,
            communications: communicationsRes.data,
            onboardingPayments: onboardingPaymentsRes.data,
            expenses: expensesRes.data,
            profitLedger: profitLedgerRes.data,
            electricityReadings: electricityRes.data,
            complaints: complaintsRes.data,
            foodMenus: foodMenusRes.data,
            notices: noticesRes.data,
            pendingApprovals: pendingApprovalsRes.data,
            pendingVerifications: pendingVerificationsRes.data,
            onboardingInvites: onboardingInvitesRes.data,
            acMeterRooms: acMeterRoomsRes?.data || [],
            acMeterReadings: acMeterReadingsRes?.data || [],
            filters: { propertyId, status: bedStatus, payStatus, payMode, payType, ledgerMonth },
            returnTo: `/manager?tab=${encodeURIComponent(activeTab)}${propertyId ? `&propertyId=${propertyId}` : ''}${bedStatus ? `&status=${encodeURIComponent(bedStatus)}` : ''}${ledgerMonth ? `&ledgerMonth=${encodeURIComponent(ledgerMonth)}` : ''}${payStatus ? `&payStatus=${encodeURIComponent(payStatus)}` : ''}${payMode ? `&payMode=${encodeURIComponent(payMode)}` : ''}${payType ? `&payType=${encodeURIComponent(payType)}` : ''}`
        });
    } catch (err) {
        if (handleApiUnauthorized(err, req, res)) return;
        setFlash(res, 'danger', extractApiError(err, 'Failed to load Manager dashboard.'));
        return res.render('manager/dashboard', {
            title: 'Manager Operations',
            activeTab,
            properties: [],
            selectedPropertyId: null,
            paymentSettings: null,
            paymentSettingsMap: {},
            occupancy: {
                summary: { totalRooms: 0, totalBeds: 0, availableBeds: 0, reservedBeds: 0, occupiedBeds: 0, maintenanceBeds: 0, occupancyRatePercent: 0 },
                rooms: []
            },
            bookings: [],
            guests: [],
            invoices: [],
            communications: [],
            onboardingPayments: [],
            expenses: [],
            profitLedger: null,
            electricityReadings: [],
            complaints: [],
            foodMenus: [],
            notices: [],
            pendingApprovals: [],
            pendingVerifications: [],
            onboardingInvites: [],
            acMeterRooms: [],
            acMeterReadings: [],
            filters: { propertyId, status: bedStatus, payStatus, payMode, payType, ledgerMonth },
            returnTo: '/manager'
        });
    }
});

module.exports = router;
