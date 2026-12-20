(() => {
    const data = window.__PGMS_ONBOARDING_DATA__;
    const form = document.getElementById('twoModeOnboardingForm');
    if (!data || !form) return;

    const basePath = data.basePath || '/owner';
    const rooms = Array.isArray(data.rooms) ? data.rooms : [];

    // Elements
    const propSelect = document.getElementById('onbPropertySelect');
    const floorTabsEl = document.getElementById('onbFloorTabs');
    const roomPillsDividerEl = document.getElementById('onbRoomPillsDivider');
    const roomPillsEl = document.getElementById('onbRoomPills');
    const gridEl = document.getElementById('onbBedPickerGrid');
    const bedIdInput = document.getElementById('onbBedIdInput');
    const searchInput = document.getElementById('onbRoomSearch');
    const acSelect = document.getElementById('onbFilterAc');
    const sharingSelect = document.getElementById('onbFilterSharing');
    const maxRentInput = document.getElementById('onbFilterMaxRent');
    const bathCheck = document.getElementById('onbFilterBath');
    const resetFiltersBtn = document.getElementById('onbResetFilters');

    const nameInput = document.getElementById('onbGuestName');
    const phoneInput = document.getElementById('onbWhatsAppNumber');
    const checkInInput = document.getElementById('onbCheckInDate');
    const rentInput = document.getElementById('onbMonthlyRent');
    const depositInput = document.getElementById('onbSecurityDeposit');

    const manualSection = document.getElementById('manualOnboardingDetailsSection');
    const selfSection = document.getElementById('selfOnboardingInfoSection');
    const manualRequiredFields = form.querySelectorAll('[data-manual-required]');
    const idLast4Input = document.getElementById('onbIdProofLast4');
    const idFileInput = document.getElementById('onbIdFileInput');
    const idBase64Input = document.getElementById('onbIdBase64Input');
    const idFileMetaEl = document.getElementById('onbIdFileMeta');
    const idClearBtn = document.getElementById('onbIdClearBtn');
    const manualPaymentModeSelect = document.getElementById('onbManualPaymentMode');
    const paymentRefWrap = document.getElementById('onbPaymentRefWrap');
    const paymentRefInput = document.getElementById('onbPaymentReference');
    const submitBtn = document.getElementById('onbSubmitBtn');
    const clientAlertEl = document.getElementById('onbClientError');

    // Summary elements
    const sumModeEl = document.getElementById('summaryModeText');
    const sumBedEl = document.getElementById('summaryBedText');
    const sumBedSubEl = document.getElementById('summaryBedSubText');
    const sumRentEl = document.getElementById('summaryRentAmount');
    const sumDepositEl = document.getElementById('summaryDepositAmount');
    const sumOptionEl = document.getElementById('summaryOptionLabel');
    const sumTotalEl = document.getElementById('summaryTotalPayable');
    const sumPayNoteEl = document.getElementById('summaryPaymentNote');

    const bookingIdInput = document.getElementById('onbBookingIdInput');
    const urlParams = new URLSearchParams(window.location.search);
    const paramBookingId = Number(urlParams.get('bookingId') || 0);
    const paramPaidDeposit = Math.max(0, Number(urlParams.get('paidDeposit') || 0));

    const state = {
        mode: 'invite', // 'manual' | 'invite'
        propertyId: Number(propSelect?.value || data.defaultPropertyId || 0),
        floorFilter: 'all', // 'all' or numeric floor level string
        selectedUnitId: null, // active room/hall pill when a specific floor is chosen
        selectedBedId: null,
        bookingId: paramBookingId > 0 ? paramBookingId : null,
        paidDepositCredit: paramPaidDeposit
    };

    const escapeHtml = (str) => String(str ?? '')
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#39;');

    const formatInr = (num) => {
        const val = Math.max(0, Number(num) || 0);
        return `INR ${val.toLocaleString('en-IN', { maximumFractionDigits: 2 })}`;
    };

    const showClientError = (msg) => {
        if (!clientAlertEl) return;
        if (!msg) {
            clientAlertEl.classList.add('d-none');
            clientAlertEl.textContent = '';
            return;
        }
        clientAlertEl.textContent = msg;
        clientAlertEl.classList.remove('d-none');
    };

    const getPropertyRentableUnits = (pid) => {
        return rooms.filter((r) =>
            (!pid || Number(r.propertyId) === Number(pid)) &&
            r.hasBeds !== false &&
            Array.isArray(r.beds) &&
            r.beds.length > 0
        );
    };

    const findBedContext = (bedId) => {
        if (!bedId) return null;
        for (const room of rooms) {
            const bed = (room.beds || []).find((b) => Number(b.id) === Number(bedId));
            if (bed) return { room, bed };
        }
        return null;
    };

    const roomMatchesFilters = (room) => {
        if (state.floorFilter !== 'all' && String(room.floor ?? 0) !== String(state.floorFilter)) {
            return false;
        }

        const query = (searchInput?.value || '').trim().toLowerCase();
        if (query && !String(room.roomNumber || '').toLowerCase().includes(query)) {
            return false;
        }

        const acVal = acSelect?.value || 'all';
        if (acVal === 'ac' && !room.isAc) return false;
        if (acVal === 'non-ac' && room.isAc) return false;

        if (bathCheck?.checked && !room.hasAttachedBathroom) return false;

        const sharingVal = sharingSelect?.value || 'all';
        const bedCount = (room.beds || []).length;
        if (sharingVal === '1' && bedCount !== 1) return false;
        if (sharingVal === '2' && bedCount !== 2) return false;
        if (sharingVal === '3' && bedCount !== 3) return false;
        if (sharingVal === '4plus' && bedCount < 4) return false;

        const maxRent = Number(maxRentInput?.value || 0);
        if (maxRent > 0) {
            const hasBedWithinBudget = (room.beds || []).some((b) => Number(b.monthlyRent || room.baseRent || 0) <= maxRent);
            if (!hasBedWithinBudget) return false;
        }

        return true;
    };

    const getBedStatusMeta = (status) => {
        switch (status) {
            case 'Vacant':
                return { label: 'Free', icon: 'bi-check-circle-fill', selectable: true };
            case 'Reserved':
                return { label: 'Held', icon: 'bi-hourglass-split', selectable: false };
            case 'Occupied':
                return { label: 'Occupied', icon: 'bi-person-fill-lock', selectable: false };
            case 'Maintenance':
                return { label: 'Maintenance', icon: 'bi-tools', selectable: false };
            default:
                return { label: status || 'Unavailable', icon: 'bi-dash-circle', selectable: false };
        }
    };

    const renderFloorTabs = () => {
        if (!floorTabsEl) return;
        const units = getPropertyRentableUnits(state.propertyId);

        const floorMap = new Map();
        let totalFree = 0;

        for (const u of units) {
            const level = Number(u.floor ?? 0);
            const freeInUnit = (u.beds || []).filter((b) => b.status === 'Vacant').length;
            totalFree += freeInUnit;
            if (!floorMap.has(level)) {
                const defaultLabel = level === 0 ? 'Ground' : `Floor ${level}`;
                floorMap.set(level, {
                    level,
                    label: u.floorLabel || defaultLabel,
                    free: freeInUnit
                });
            } else {
                floorMap.get(level).free += freeInUnit;
            }
        }

        const sortedFloors = Array.from(floorMap.values()).sort((a, b) => a.level - b.level);
        if (state.floorFilter !== 'all' && !floorMap.has(Number(state.floorFilter))) {
            state.floorFilter = 'all';
            state.selectedUnitId = null;
        }

        const parts = [];
        parts.push(`
            <button type="button" class="pgms-floor-tab text-nowrap ${state.floorFilter === 'all' ? 'active' : ''}" data-floor-filter="all">
                All Floors <span class="badge rounded-pill text-bg-secondary ms-1">${totalFree} free</span>
            </button>
        `);

        sortedFloors.forEach((f) => {
            const active = String(state.floorFilter) === String(f.level);
            parts.push(`
                <button type="button" class="pgms-floor-tab text-nowrap ${active ? 'active' : ''}" data-floor-filter="${f.level}">
                    ${escapeHtml(f.label)}
                    <span class="badge rounded-pill ${f.free > 0 ? 'text-bg-success' : 'text-bg-secondary'} ms-1">${f.free} free</span>
                </button>
            `);
        });

        floorTabsEl.innerHTML = parts.join('');
    };

    const formatRoomPillLabel = (unit) => {
        const isHall = String(unit.unitType || 'Room').toLowerCase() === 'hall';
        const rawName = String(unit.roomNumber || '').trim();
        if (isHall) {
            return rawName.toLowerCase().startsWith('hall') ? rawName : `Hall ${rawName}`;
        }
        return rawName.toLowerCase().startsWith('room') ? rawName : `Room ${rawName}`;
    };

    const compareUnitsAscending = (a, b) =>
        Number(a.floor ?? 0) - Number(b.floor ?? 0) ||
        String(a.roomNumber || '').localeCompare(String(b.roomNumber || ''), undefined, { numeric: true, sensitivity: 'base' });

    const selectDefaultFloorAndUnit = () => {
        const units = getPropertyRentableUnits(state.propertyId).slice().sort(compareUnitsAscending);
        if (units.length === 0) {
            state.floorFilter = 'all';
            state.selectedUnitId = null;
            return;
        }

        const firstVacantUnit = units.find((u) => (u.beds || []).some((b) => b.status === 'Vacant'));
        const targetUnit = firstVacantUnit || units[0];
        state.floorFilter = String(Number(targetUnit.floor ?? 0));
        state.selectedUnitId = Number(targetUnit.id);
    };

    const renderRoomPillsAndGetFilteredUnits = () => {
        const matchingUnits = getPropertyRentableUnits(state.propertyId).filter(roomMatchesFilters);
        matchingUnits.sort(compareUnitsAscending);

        if (state.floorFilter === 'all') {
            state.selectedUnitId = null;
            if (roomPillsEl) {
                roomPillsEl.classList.add('d-none');
                roomPillsEl.innerHTML = '';
            }
            if (roomPillsDividerEl) roomPillsDividerEl.classList.add('d-none');
            return matchingUnits;
        }

        if (matchingUnits.length === 0) {
            state.selectedUnitId = null;
            if (roomPillsEl) {
                roomPillsEl.classList.add('d-none');
                roomPillsEl.innerHTML = '';
            }
            if (roomPillsDividerEl) roomPillsDividerEl.classList.add('d-none');
            return [];
        }

        const stillExists = matchingUnits.some((u) => Number(u.id) === Number(state.selectedUnitId));
        if (!stillExists) {
            const firstWithFree = matchingUnits.find((u) => (u.beds || []).some((b) => b.status === 'Vacant'));
            state.selectedUnitId = Number((firstWithFree || matchingUnits[0]).id);
        }

        if (roomPillsDividerEl) roomPillsDividerEl.classList.remove('d-none');
        if (roomPillsEl) {
            roomPillsEl.classList.remove('d-none');
            roomPillsEl.innerHTML = matchingUnits.map((u) => {
                const isSelected = Number(u.id) === Number(state.selectedUnitId);
                const freeCount = (u.beds || []).filter((b) => b.status === 'Vacant').length;
                return `
                    <button type="button"
                        class="btn btn-sm rounded-pill text-nowrap flex-shrink-0 ${isSelected ? 'btn-primary fw-semibold shadow-sm' : 'btn-outline-secondary'}"
                        role="tab"
                        aria-selected="${isSelected ? 'true' : 'false'}"
                        data-unit-pill="${u.id}">
                        ${escapeHtml(formatRoomPillLabel(u))}
                        <span class="badge rounded-pill ms-1 ${isSelected ? 'bg-white text-primary' : (freeCount > 0 ? 'text-bg-success' : 'text-bg-secondary')}">${freeCount}</span>
                    </button>
                `;
            }).join('');
        }

        return matchingUnits.filter((u) => Number(u.id) === Number(state.selectedUnitId));
    };

    const renderBedGrid = () => {
        if (!gridEl) return;
        const units = renderRoomPillsAndGetFilteredUnits();

        if (units.length === 0) {
            gridEl.innerHTML = `
                <div class="col-12 p-4 text-center border rounded-3" style="background: var(--bg-subtle); border-style: dashed !important;">
                    <i class="bi bi-funnel text-muted fs-4 d-block mb-1"></i>
                    <div class="fw-semibold small">No matching rooms or halls found</div>
                    <div class="text-muted small mb-2">Try clearing filters or switching to another floor.</div>
                    <button type="button" class="btn btn-outline-secondary btn-sm" id="onbEmptyResetBtn">Reset Filters</button>
                </div>
            `;
            document.getElementById('onbEmptyResetBtn')?.addEventListener('click', resetFilters);
            return;
        }

        units.sort((a, b) => Number(a.floor ?? 0) - Number(b.floor ?? 0) || String(a.roomNumber).localeCompare(String(b.roomNumber), undefined, { numeric: true }));

        gridEl.innerHTML = units.map((u) => {
            const isHall = String(u.unitType || 'Room').toLowerCase() === 'hall';
            const floorText = u.floorLabel || (Number(u.floor ?? 0) === 0 ? 'Ground' : `Floor ${u.floor}`);
            const bedsHtml = (u.beds || []).map((b) => {
                const meta = getBedStatusMeta(b.status);
                const isConvertingReservedBed = Boolean(state.bookingId && Number(b.id) === Number(state.selectedBedId) && b.status === 'Reserved');
                const isSelectable = meta.selectable || isConvertingReservedBed;
                const isSelected = Number(b.id) === Number(state.selectedBedId);
                const rentVal = Number(b.monthlyRent || u.baseRent || 0);
                const iconClass = isSelected ? 'bi-check2-square' : meta.icon;
                const statusWord = isSelected ? 'Selected' : meta.label;
                const disabledAttr = isSelectable ? '' : 'disabled aria-disabled="true"';

                return `
                    <button type="button"
                        class="pgms-bed-btn pgms-bed-btn-${escapeHtml(b.status)} ${isSelected ? 'is-selected' : ''}"
                        data-bed-select="${b.id}"
                        data-bed-rent="${rentVal}"
                        ${disabledAttr}
                        title="${escapeHtml(u.roomNumber)} - Bed ${escapeHtml(b.bedLabel)} (${meta.label})">
                        <i class="bi ${iconClass}"></i>
                        <span>Bed ${escapeHtml(b.bedLabel)}</span>
                        <span class="opacity-75">· ${statusWord}</span>
                        ${isSelectable ? `<span class="fw-bold">· ₹${rentVal.toLocaleString('en-IN')}</span>` : ''}
                    </button>
                `;
            }).join('');

            return `
                <div class="pgms-unit-picker-card">
                    <div class="d-flex justify-content-between align-items-start gap-2">
                        <div>
                            <div class="d-flex align-items-center gap-1 flex-wrap">
                                <span class="badge ${isHall ? 'text-bg-info' : 'text-bg-primary'} bg-opacity-75">${isHall ? 'Hall' : 'Room'}</span>
                                <span class="fw-bold">${escapeHtml(u.roomNumber)}</span>
                                <span class="text-muted small">· ${escapeHtml(floorText)}</span>
                            </div>
                            <div class="text-muted small mt-1">
                                ${escapeHtml(u.sharingType || `${(u.beds || []).length}-Sharing`)}
                                · ${u.isAc ? 'AC' : 'Non-AC'}
                                ${u.hasAttachedBathroom ? ' · Attached Bath' : (u.hasCommonBathroom ? ' · Common Bath' : '')}
                                ${u.hasBalcony ? ' · Balcony' : ''}
                            </div>
                        </div>
                    </div>
                    <div class="d-flex flex-wrap gap-2">
                        ${bedsHtml}
                    </div>
                </div>
            `;
        }).join('');
    };

    const selectBed = (bedId, fillValues = true) => {
        const ctx = findBedContext(bedId);
        if (!ctx || ctx.bed.status !== 'Vacant') {
            state.selectedBedId = null;
            if (bedIdInput) bedIdInput.value = '';
            updateSummary();
            renderBedGrid();
            return;
        }

        state.selectedBedId = Number(ctx.bed.id);
        if (bedIdInput) bedIdInput.value = String(ctx.bed.id);
        showClientError('');

        if (fillValues) {
            const rentVal = Number(ctx.bed.monthlyRent || ctx.room.baseRent || 0);
            if (rentInput && rentVal > 0) {
                rentInput.value = String(rentVal);
            }
            if (depositInput && !depositInput.dataset.userEdited) {
                depositInput.value = rentVal > 0 ? String(rentVal) : '';
            }
        }

        renderBedGrid();
        updateSummary();
    };

    const autoPickFirstFreeBed = () => {
        const units = getPropertyRentableUnits(state.propertyId).slice().sort(compareUnitsAscending);
        const preferredUnit = units.find((u) => Number(u.id) === Number(state.selectedUnitId));
        if (preferredUnit) {
            const freeInPreferred = (preferredUnit.beds || []).find((b) => b.status === 'Vacant');
            if (freeInPreferred) {
                selectBed(freeInPreferred.id, true);
                return;
            }
        }
        for (const u of units) {
            const freeBed = (u.beds || []).find((b) => b.status === 'Vacant');
            if (freeBed) {
                state.floorFilter = String(Number(u.floor ?? 0));
                state.selectedUnitId = Number(u.id);
                renderFloorTabs();
                selectBed(freeBed.id, true);
                return;
            }
        }
        state.selectedBedId = null;
        if (bedIdInput) bedIdInput.value = '';
        if (rentInput) rentInput.value = '';
        renderBedGrid();
        updateSummary();
    };

    const updateSummary = () => {
        const ctx = findBedContext(state.selectedBedId);
        if (ctx) {
            const floorText = ctx.room.floorLabel || (Number(ctx.room.floor ?? 0) === 0 ? 'Ground' : `Floor ${ctx.room.floor}`);
            if (sumBedEl) sumBedEl.textContent = `${ctx.room.roomNumber} · Bed ${ctx.bed.bedLabel}`;
            if (sumBedSubEl) sumBedSubEl.textContent = `${ctx.room.propertyName} · ${floorText} · ${ctx.room.sharingType || ''} (${ctx.room.isAc ? 'AC' : 'Non-AC'})`;
        } else {
            if (sumBedEl) sumBedEl.textContent = 'No bed selected';
            if (sumBedSubEl) sumBedSubEl.textContent = 'Choose a Free bed from Step 1';
        }

        const rent = Number(rentInput?.value || 0);
        const deposit = Number(depositInput?.value || 0);
        const opt = form.querySelector('input[name="initialPaymentOption"]:checked')?.value || 'RentAndDeposit';
        const isRentAndDeposit = opt !== 'RentOnly';
        const billingCycle = form.querySelector('input[name="billingCycleType"]:checked')?.value || 'Anniversary';

        const parseIso = (raw) => {
            const m = String(raw || '').match(/^(\d{4})-(\d{2})-(\d{2})$/);
            return m ? new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3])) : new Date();
        };
        const fmtDmy = (d) => `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}/${d.getFullYear()}`;
        const addMonthsClamped = (d, months) => {
            const targetMonth = d.getMonth() + months;
            const targetYear = d.getFullYear() + Math.floor(targetMonth / 12);
            const modMonth = ((targetMonth % 12) + 12) % 12;
            const maxDay = new Date(targetYear, modMonth + 1, 0).getDate();
            return new Date(targetYear, modMonth, Math.min(d.getDate(), maxDay));
        };

        const checkIn = parseIso(checkInInput?.value);
        const daysInMonth = new Date(checkIn.getFullYear(), checkIn.getMonth() + 1, 0).getDate();
        const monthShort = checkIn.toLocaleString('en-IN', { month: 'short' });

        let initialRent = rent;
        let prorataDays = null;
        let nextDue = addMonthsClamped(checkIn, 1);

        if (billingCycle === 'CalendarFirst') {
            nextDue = new Date(checkIn.getFullYear(), checkIn.getMonth() + 1, 1);
            if (checkIn.getDate() !== 1 && rent > 0) {
                prorataDays = daysInMonth - checkIn.getDate() + 1;
                initialRent = Math.round((rent / daysInMonth) * prorataDays);
            }
        }

        const preDue = new Date(nextDue.getFullYear(), nextDue.getMonth(), nextDue.getDate() - 2);
        const grossTotal = isRentAndDeposit ? (initialRent + deposit) : initialRent;
        const creditApplied = state.paidDepositCredit > 0 ? Math.min(grossTotal, state.paidDepositCredit) : 0;
        const total = Math.max(0, grossTotal - creditApplied);

        const creditRow = document.getElementById('summaryCreditedDepositRow');
        const creditEl = document.getElementById('summaryCreditedDeposit');
        if (creditRow && creditEl) {
            creditRow.classList.toggle('d-none', creditApplied <= 0);
            creditEl.textContent = `-${formatInr(creditApplied)}`;
        }

        const psMap = window.PGMS_PAYMENT_SETTINGS || {};
        const ps = state.propertyId ? (psMap[String(state.propertyId)] || psMap[Number(state.propertyId)] || null) : null;
        const policyEl = document.getElementById('onbDepositPolicyBadge');
        const step2PolicyEl = document.getElementById('onbStep2PolicyBadge');
        if (ps) {
            const label = ps.depositRefundPolicy === 'NonRefundable'
                ? 'Non-Refundable'
                : (ps.depositRefundPolicy === 'PartiallyRefundable' ? 'Partially Refundable' : 'Refundable');
            const policyHtml = `<i class="bi bi-shield-check text-primary me-1"></i><strong>Policy (${label}):</strong> ${escapeHtml(ps.depositPolicyNote || label)}`;
            if (policyEl) {
                policyEl.innerHTML = policyHtml;
                policyEl.classList.remove('d-none');
            }
            if (step2PolicyEl) {
                step2PolicyEl.innerHTML = policyHtml;
                step2PolicyEl.classList.remove('d-none');
            }
        } else {
            if (policyEl) policyEl.classList.add('d-none');
            if (step2PolicyEl) step2PolicyEl.classList.add('d-none');
        }

        if (manualPaymentModeSelect) {
            const cashfreeOpt = manualPaymentModeSelect.querySelector('[data-setting-mode="Cashfree"]');
            const upiOpt = manualPaymentModeSelect.querySelector('[data-setting-mode="DirectUpi"]');
            const cashOpt = manualPaymentModeSelect.querySelector('[data-setting-mode="Cash"]');

            const allowCashfree = ps ? Boolean(ps.enableCashfree) : true;
            const allowUpi = ps ? Boolean(ps.enableDirectUpi) : false;
            const allowCash = ps ? Boolean(ps.enableCash) : true;

            if (cashfreeOpt) { cashfreeOpt.hidden = !allowCashfree; cashfreeOpt.disabled = !allowCashfree; }
            if (upiOpt) { upiOpt.hidden = !allowUpi; upiOpt.disabled = !allowUpi; }
            if (cashOpt) { cashOpt.hidden = !allowCash; cashOpt.disabled = !allowCash; }

            const selectedOpt = manualPaymentModeSelect.options[manualPaymentModeSelect.selectedIndex];
            if (selectedOpt && selectedOpt.disabled) {
                manualPaymentModeSelect.value = 'NotPaid';
            }

            const methodInput = document.getElementById('onbPaymentMethodInput');
            const val = manualPaymentModeSelect.value;
            if (methodInput) {
                methodInput.value = val === 'Cashfree'
                    ? 'Cashfree'
                    : (val === 'Upi' ? 'DirectUpi' : (val === 'Cash' ? 'Cash' : (allowCashfree ? 'Cashfree' : (allowUpi ? 'DirectUpi' : 'Cash'))));
            }

            const onbUpiBox = document.getElementById('onbDirectUpiBox');
            const isUpiSel = val === 'Upi';
            if (onbUpiBox) {
                onbUpiBox.classList.toggle('d-none', !isUpiSel);
                if (isUpiSel && ps) {
                    const qr = document.getElementById('onbUpiQrImg');
                    if (qr) {
                        qr.src = ps.upiQrImageUrl || '';
                        qr.classList.toggle('d-none', !ps.upiQrImageUrl);
                    }
                    const idEl = document.getElementById('onbUpiId');
                    if (idEl) idEl.textContent = ps.upiId || 'Not configured';
                    const mobEl = document.getElementById('onbUpiMobile');
                    if (mobEl) mobEl.textContent = ps.upiMobileNumber || '-';
                    const bankEl = document.getElementById('onbUpiBankName');
                    if (bankEl) bankEl.textContent = ps.bankAccountHolderName || 'Not configured';
                    const copyUpiBtn = document.getElementById('onbCopyUpiBtn');
                    if (copyUpiBtn) copyUpiBtn.setAttribute('data-copy-text', ps.upiId || '');
                    const dlEl = document.getElementById('onbUpiDeepLink');
                    if (dlEl) {
                        if (ps.upiId) {
                            dlEl.href = `upi://pay?pa=${encodeURIComponent(ps.upiId)}&pn=${encodeURIComponent(ps.bankAccountHolderName || ps.propertyName || 'PG')}&am=${encodeURIComponent(total.toFixed(2))}&cu=INR`;
                            dlEl.classList.remove('d-none');
                        } else {
                            dlEl.classList.add('d-none');
                        }
                    }
                }
            }
            const awaitingCheck = document.getElementById('onbAwaitingScreenshotCheck');
            if (paymentRefWrap) {
                const showRef = val === 'Cash' || (val === 'Upi' && (!awaitingCheck || !awaitingCheck.checked));
                paymentRefWrap.classList.toggle('d-none', !showRef);
            }
        }

        const annHint = document.getElementById('cycleAnniversaryHint');
        if (annHint) {
            annHint.textContent = `e.g., Pay monthly on day ${checkIn.getDate()}`;
        }

        const prevDueNow = document.getElementById('previewDueNowText');
        const prevNextDue = document.getElementById('previewNextDueText');
        const prevReminders = document.getElementById('previewRemindersText');

        if (prevDueNow) {
            if (billingCycle === 'CalendarFirst' && prorataDays !== null) {
                const basePart = `Pro-rata (${prorataDays} days of ${monthShort}): ₹${formatInr(initialRent)}`;
                prevDueNow.textContent = isRentAndDeposit
                    ? `${basePart} + Deposit: ₹${formatInr(deposit)} = ₹${formatInr(total)}`
                    : `${basePart} = ₹${formatInr(total)}`;
            } else {
                prevDueNow.textContent = isRentAndDeposit
                    ? `Full Month Rent (₹${formatInr(initialRent)}) + Deposit (₹${formatInr(deposit)}) = ₹${formatInr(total)}`
                    : `Full Month Rent = ₹${formatInr(total)}`;
            }
        }
        if (prevNextDue) prevNextDue.textContent = fmtDmy(nextDue);
        if (prevReminders) prevReminders.textContent = `${fmtDmy(preDue)} (2 days before) & ${fmtDmy(nextDue)} (due day)`;

        if (sumRentEl) sumRentEl.textContent = formatInr(initialRent);
        if (sumDepositEl) sumDepositEl.textContent = isRentAndDeposit ? formatInr(deposit) : 'Deferred (INR 0)';
        if (sumOptionEl) sumOptionEl.textContent = isRentAndDeposit ? 'Rent + Deposit' : 'Rent Only';
        if (sumTotalEl) sumTotalEl.textContent = formatInr(total);

        if (sumModeEl) {
            sumModeEl.textContent = state.mode === 'invite'
                ? 'Mode B · Guest Self-Onboarding'
                : 'Mode A · Owner-Filled Desk Onboarding';
        }

        if (sumPayNoteEl) {
            if (state.mode === 'invite') {
                sumPayNoteEl.textContent = 'Holds bed for 48h. Stay activates only after verified Cashfree payment.';
            } else {
                const mode = manualPaymentModeSelect?.value || 'NotPaid';
                sumPayNoteEl.textContent = mode === 'NotPaid'
                    ? 'Activates bed as Occupied with an Unpaid initial invoice.'
                    : `Activates bed as Occupied and marks invoice Paid (${mode}).`;
            }
        }
    };

    const syncMode = () => {
        const chosen = form.querySelector('input[name="onboardingModeChoice"]:checked')?.value || 'manual';
        state.mode = chosen === 'invite' ? 'invite' : 'manual';
        const isInvite = state.mode === 'invite';

        form.querySelectorAll('.pgms-mode-card').forEach((card) => {
            const cardMode = card.getAttribute('data-mode-card');
            card.classList.toggle('is-selected', cardMode === state.mode);
        });

        form.action = isInvite ? '/ops/onboarding/invite' : '/ops/onboarding/manual';
        if (nameInput) nameInput.name = isInvite ? 'guestName' : 'fullName';

        manualSection?.classList.toggle('d-none', isInvite);
        selfSection?.classList.toggle('d-none', !isInvite);

        manualRequiredFields.forEach((el) => {
            el.required = !isInvite;
        });

        if (submitBtn) {
            submitBtn.innerHTML = isInvite
                ? '<i class="bi bi-whatsapp me-2"></i>Hold bed &amp; send WhatsApp link'
                : '<i class="bi bi-check2-circle me-2"></i>Activate stay and create invoice';
            submitBtn.className = isInvite
                ? 'btn btn-success w-100 fw-semibold py-2'
                : 'btn btn-primary w-100 fw-semibold py-2';
        }

        updateSummary();
    };

    const syncPaymentReferenceVisibility = () => {
        if (!manualPaymentModeSelect || !paymentRefWrap) return;
        const mode = manualPaymentModeSelect.value;
        const needsRef = mode !== 'NotPaid';
        paymentRefWrap.classList.toggle('d-none', !needsRef);
        if (!needsRef && paymentRefInput) {
            paymentRefInput.value = '';
        }
        updateSummary();
    };

    const setDefaultInviteMode = () => {
        const inviteRadio = form.querySelector('#modeInviteRadio');
        if (inviteRadio) inviteRadio.checked = true;
        syncMode();
    };

    const resetFilters = () => {
        if (searchInput) searchInput.value = '';
        if (acSelect) acSelect.value = 'all';
        if (sharingSelect) sharingSelect.value = 'all';
        if (maxRentInput) maxRentInput.value = '';
        if (bathCheck) bathCheck.checked = false;
        setDefaultInviteMode();
        selectDefaultFloorAndUnit();
        renderFloorTabs();
        renderBedGrid();
    };

    const fetchPropertyPaymentSettings = async (pid) => {
        if (!pid) return;
        try {
            const resp = await fetch(`/ops/properties/${encodeURIComponent(pid)}/payment-settings`, {
                headers: { 'Accept': 'application/json' }
            });
            if (resp.ok) {
                const psData = await resp.json();
                window.PGMS_PAYMENT_SETTINGS = window.PGMS_PAYMENT_SETTINGS || {};
                window.PGMS_PAYMENT_SETTINGS[String(pid)] = psData;
                updateSummary();
            }
        } catch {
            // Keep cached payment settings on network failure
        }
    };

    // Event bindings
    propSelect?.addEventListener('change', () => {
        state.propertyId = Number(propSelect.value || 0);
        setDefaultInviteMode();
        selectDefaultFloorAndUnit();
        renderFloorTabs();
        autoPickFirstFreeBed();
        fetchPropertyPaymentSettings(state.propertyId);
    });

    floorTabsEl?.addEventListener('click', (e) => {
        const btn = e.target.closest('[data-floor-filter]');
        if (!btn) return;
        state.floorFilter = btn.getAttribute('data-floor-filter') || 'all';
        state.selectedUnitId = null;
        renderFloorTabs();
        renderBedGrid();
    });

    roomPillsEl?.addEventListener('click', (e) => {
        const btn = e.target.closest('[data-unit-pill]');
        if (!btn) return;
        state.selectedUnitId = Number(btn.getAttribute('data-unit-pill') || 0);
        renderBedGrid();
    });

    gridEl?.addEventListener('click', (e) => {
        const btn = e.target.closest('[data-bed-select]');
        if (!btn || btn.disabled) return;
        const bid = Number(btn.getAttribute('data-bed-select'));
        if (bid > 0) {
            selectBed(bid, true);
        }
    });

    [searchInput, maxRentInput].forEach((el) => el?.addEventListener('input', renderBedGrid));
    [acSelect, sharingSelect, bathCheck].forEach((el) => el?.addEventListener('change', renderBedGrid));
    resetFiltersBtn?.addEventListener('click', resetFilters);

    rentInput?.addEventListener('input', () => {
        if (depositInput && !depositInput.dataset.userEdited) {
            depositInput.value = rentInput.value;
        }
        updateSummary();
    });
    depositInput?.addEventListener('input', () => {
        depositInput.dataset.userEdited = 'true';
        updateSummary();
    });
    form.querySelectorAll('input[name="initialPaymentOption"]').forEach((r) => r.addEventListener('change', updateSummary));
    form.querySelectorAll('input[name="billingCycleType"]').forEach((r) => r.addEventListener('change', updateSummary));
    checkInInput?.addEventListener('change', updateSummary);
    form.querySelectorAll('input[name="onboardingModeChoice"]').forEach((r) => r.addEventListener('change', syncMode));
    manualPaymentModeSelect?.addEventListener('change', syncPaymentReferenceVisibility);

    // ID File Reader (PNG/JPG/WEBP/PDF up to 5 MB)
    idFileInput?.addEventListener('change', () => {
        const file = idFileInput.files?.[0];
        if (!file) {
            if (idBase64Input) idBase64Input.value = '';
            if (idFileMetaEl) idFileMetaEl.textContent = 'PNG, JPG, WEBP or PDF (max 5 MB). Stored securely in private storage.';
            idClearBtn?.classList.add('d-none');
            return;
        }
        if (file.size > 5 * 1024 * 1024) {
            showClientError('ID document must be 5 MB or smaller.');
            idFileInput.value = '';
            if (idBase64Input) idBase64Input.value = '';
            return;
        }
        showClientError('');
        const reader = new FileReader();
        reader.onload = () => {
            if (idBase64Input) idBase64Input.value = typeof reader.result === 'string' ? reader.result : '';
            if (idFileMetaEl) {
                idFileMetaEl.innerHTML = `<i class="bi bi-shield-lock-fill text-success me-1"></i>Ready: <strong>${escapeHtml(file.name)}</strong> (${(file.size / 1024).toFixed(0)} KB)`;
            }
            idClearBtn?.classList.remove('d-none');
        };
        reader.readAsDataURL(file);
    });

    idClearBtn?.addEventListener('click', () => {
        if (idFileInput) idFileInput.value = '';
        if (idBase64Input) idBase64Input.value = '';
        if (idFileMetaEl) idFileMetaEl.textContent = 'PNG, JPG, WEBP or PDF (max 5 MB). Stored securely in private storage.';
        idClearBtn.classList.add('d-none');
    });

    // Enforce last 4 characters rule on input
    idLast4Input?.addEventListener('input', () => {
        const clean = idLast4Input.value.replace(/[^A-Za-z0-9]/g, '').toUpperCase().slice(0, 4);
        if (idLast4Input.value !== clean) idLast4Input.value = clean;
    });

    // Form submission validation
    form.addEventListener('submit', (e) => {
        showClientError('');

        if (!bedIdInput?.value) {
            e.preventDefault();
            showClientError('Please select a Free bed in Step 1 before submitting.');
            gridEl?.scrollIntoView({ behavior: 'smooth', block: 'center' });
            return;
        }

        const digits = (phoneInput?.value || '').replace(/\D/g, '');
        const normalized10 = digits.length === 12 && digits.startsWith('91')
            ? digits.slice(2)
            : (digits.length === 11 && digits.startsWith('0') ? digits.slice(1) : digits);
        if (!/^[6-9]\d{9}$/.test(normalized10)) {
            e.preventDefault();
            showClientError('Please enter a valid 10-digit Indian WhatsApp mobile number starting with 6–9.');
            phoneInput?.focus();
            return;
        }

        if (Number(rentInput?.value || 0) <= 0) {
            e.preventDefault();
            showClientError('Agreed monthly rent must be greater than zero.');
            rentInput?.focus();
            return;
        }

        if (state.mode === 'manual' && idLast4Input?.value && idLast4Input.value.trim().length !== 4) {
            e.preventDefault();
            showClientError('Please enter exact last 4 characters of the ID document.');
            idLast4Input.focus();
            return;
        }

        if (!form.checkValidity()) {
            e.preventDefault();
            const firstInvalid = form.querySelector(':invalid');
            const labelText = firstInvalid?.closest('.col-md-3, .col-md-4, .col-md-5, .col-md-6, .col-12')
                ?.querySelector('label')?.textContent?.replace('*', '').trim() || 'Required field';
            showClientError(`Please complete "${labelText}": ${firstInvalid?.validationMessage || 'Invalid value.'}`);
            firstInvalid?.focus();
            form.reportValidity();
            return;
        }

        if (submitBtn) {
            submitBtn.disabled = true;
            submitBtn.innerHTML = '<span class="spinner-border spinner-border-sm me-2"></span>Submitting...';
        }
    });

    // Invite links Copy button
    document.querySelectorAll('[data-copy-url]').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const url = btn.getAttribute('data-copy-url');
            if (!url) return;
            try {
                await navigator.clipboard.writeText(url);
                const prev = btn.innerHTML;
                btn.innerHTML = '<i class="bi bi-check2 me-1"></i>Copied';
                setTimeout(() => { btn.innerHTML = prev; }, 1800);
            } catch {
                window.prompt('Copy self-onboarding link:', url);
            }
        });
    });

    if (manualPaymentModeSelect) {
        manualPaymentModeSelect.addEventListener('change', updateSummary);
    }
    const awaitingScreenshotEl = document.getElementById('onbAwaitingScreenshotCheck');
    if (awaitingScreenshotEl) {
        awaitingScreenshotEl.addEventListener('change', updateSummary);
    }
    const copyUpiBtnEl = document.getElementById('onbCopyUpiBtn');
    if (copyUpiBtnEl) {
        copyUpiBtnEl.addEventListener('click', async () => {
            const text = copyUpiBtnEl.getAttribute('data-copy-text') || '';
            if (!text) return;
            try {
                await navigator.clipboard.writeText(text);
                const prev = copyUpiBtnEl.innerHTML;
                copyUpiBtnEl.innerHTML = '<i class="bi bi-check2 text-success"></i>';
                setTimeout(() => { copyUpiBtnEl.innerHTML = prev; }, 1500);
            } catch {
                window.prompt('Copy UPI ID:', text);
            }
        });
    }
    if (state.propertyId) {
        fetchPropertyPaymentSettings(state.propertyId);
    }

    // Initialize defaults (and honour URL pre-selection from Visual Bed Map drawer)
    if (checkInInput && !checkInInput.value) {
        checkInInput.value = new Date().toISOString().split('T')[0];
    }

    const qPropId = Number(urlParams.get('propertyId') || 0);
    const qRoomId = Number(urlParams.get('roomId') || 0);
    const qBedId = Number(urlParams.get('bedId') || 0);
    const qMode = (urlParams.get('mode') || '').toLowerCase();

    if (qPropId > 0 && propSelect) {
        const hasProp = Array.from(propSelect.options).some(o => Number(o.value) === qPropId);
        if (hasProp) {
            propSelect.value = String(qPropId);
            state.propertyId = qPropId;
        }
    }

    if (qBedId > 0) {
        const ctx = findBedContext(qBedId);
        if (ctx) {
            state.propertyId = Number(ctx.room.propertyId);
            if (propSelect) propSelect.value = String(state.propertyId);
            state.floorFilter = String(Number(ctx.room.floor ?? 0));
            state.selectedUnitId = Number(ctx.room.id);
            renderFloorTabs();
            selectBed(qBedId, true);
        } else {
            selectDefaultFloorAndUnit();
            renderFloorTabs();
            autoPickFirstFreeBed();
        }
    } else if (qRoomId > 0) {
        const targetRoom = getPropertyRentableUnits(state.propertyId).find(u => Number(u.id) === qRoomId);
        if (targetRoom) {
            state.floorFilter = String(Number(targetRoom.floor ?? 0));
            state.selectedUnitId = Number(targetRoom.id);
            renderFloorTabs();
            autoPickFirstFreeBed();
        } else {
            selectDefaultFloorAndUnit();
            renderFloorTabs();
            autoPickFirstFreeBed();
        }
    } else {
        selectDefaultFloorAndUnit();
        renderFloorTabs();
        autoPickFirstFreeBed();
    }

    if (bookingIdInput && state.bookingId) {
        bookingIdInput.value = String(state.bookingId);
    }
    if (urlParams.get('guestName') && nameInput) {
        nameInput.value = urlParams.get('guestName');
    }
    if (urlParams.get('whatsAppNumber') && phoneInput) {
        phoneInput.value = urlParams.get('whatsAppNumber');
    }
    if (urlParams.get('checkInDate') && checkInInput) {
        checkInInput.value = urlParams.get('checkInDate');
    }
    if (qMode === 'walkin') {
        const manualRadio = form.querySelector('#modeManualRadio');
        if (manualRadio) manualRadio.checked = true;
    }

    syncPaymentReferenceVisibility();
    syncMode();
})();
