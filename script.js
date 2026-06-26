(function () {
    "use strict";

    const API = "UserHandler.ashx";
    let allUsers = [];

    /* ─── DOM refs ─── */
    const $ = (sel) => document.querySelector(sel);
    const tbody = $("#userTableBody");
    const emptyState = $("#emptyState");
    const searchInput = $("#searchInput");
    const totalCount = $("#totalCount");
    const modalOverlay = $("#modalOverlay");
    const userForm = $("#userForm");
    const modalTitle = $("#modalTitle");
    const toastContainer = $("#toastContainer");

    /* ─── Fetch wrapper ─── */
    async function api(url, options = {}) {
        const res = await fetch(url, {
            headers: { "Content-Type": "application/json" },
            ...options,
        });
        const json = await res.json();
        if (!json.success) throw new Error(json.error || "Unknown error");
        return json.data;
    }

    /* ─── Load users ─── */
    async function loadUsers() {
        try {
            const data = await api(`${API}`);
            allUsers = data.users || [];
            render();
        } catch (e) {
            toast(e.message, "error");
        }
    }

    /* ─── Render table ─── */
    function render(filter = "") {
        const lower = filter.toLowerCase();
        const filtered = allUsers.filter(
            (u) =>
                (u.FirstName || "").toLowerCase().includes(lower) ||
                (u.LastName || "").toLowerCase().includes(lower) ||
                (u.Email || "").toLowerCase().includes(lower)
        );

        tbody.innerHTML = "";
        totalCount.textContent = allUsers.length;

        if (filtered.length === 0) {
            emptyState.style.display = "block";
            tbody.parentElement.style.display = "none";
            return;
        }

        emptyState.style.display = "none";
        tbody.parentElement.style.display = "";

        filtered.forEach((u) => {
            const tr = document.createElement("tr");
            tr.innerHTML = `
                <td class="id-cell">#${u.Id}</td>
                <td class="name-cell">${esc(u.FirstName)}</td>
                <td class="name-cell">${esc(u.LastName)}</td>
                <td class="age-cell">${u.Age}</td>
                <td class="email-cell">${esc(u.Email)}</td>
                <td>
                    <div class="actions">
                        <button class="btn-icon" data-action="edit" data-id="${u.Id}" title="Редактировать">✎</button>
                        <button class="btn-icon btn-icon--danger" data-action="delete" data-id="${u.Id}" title="Удалить">🗑</button>
                    </div>
                </td>`;
            tbody.appendChild(tr);
        });
    }

    /* ─── Helpers ─── */
    function esc(s) {
        const d = document.createElement("div");
        d.textContent = s;
        return d.innerHTML;
    }

    /* ─── Modal ─── */
    function openModal(user = null) {
        if (user) {
            modalTitle.textContent = "Редактировать пользователя";
            $("#userId").value = user.Id;
            $("#userFirstName").value = user.FirstName;
            $("#userLastName").value = user.LastName;
            $("#userAge").value = user.Age;
            $("#userEmail").value = user.Email;
            $("#btnSubmit").textContent = "Обновить";
        } else {
            modalTitle.textContent = "Новый пользователь";
            userForm.reset();
            $("#userId").value = "";
            $("#btnSubmit").textContent = "Сохранить";
        }
        clearErrors();
        modalOverlay.classList.add("active");
        setTimeout(() => $("#userFirstName").focus(), 200);
    }

    function closeModal() {
        modalOverlay.classList.remove("active");
    }

    /* ─── Validation ─── */
    function validate() {
        clearErrors();
        let valid = true;
        const firstName = $("#userFirstName").value.trim();
        const lastName = $("#userLastName").value.trim();
        const age = $("#userAge").value.trim();
        const email = $("#userEmail").value.trim();

        if (!firstName) {
            showFieldError("userFirstName", "errFirstName", "Имя обязательно");
            valid = false;
        }

        if (!lastName) {
            showFieldError("userLastName", "errLastName", "Фамилия обязательна");
            valid = false;
        }

        if (!age) {
            showFieldError("userAge", "errAge", "Возраст обязателен");
            valid = false;
        } else {
            const ageNum = parseInt(age, 10);
            if (isNaN(ageNum) || ageNum <= 0 || ageNum > 120) {
                showFieldError("userAge", "errAge", "Возраст должен быть от 1 до 120");
                valid = false;
            }
        }

        if (!email) {
            showFieldError("userEmail", "errEmail", "Email обязателен");
            valid = false;
        } else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
            showFieldError("userEmail", "errEmail", "Некорректный email");
            valid = false;
        }

        return valid;
    }

    function showFieldError(inputId, errId, msg) {
        $(`#${inputId}`).classList.add("invalid");
        $(`#${errId}`).textContent = msg;
    }

    function clearErrors() {
        document.querySelectorAll(".form-input.invalid").forEach((el) => el.classList.remove("invalid"));
        document.querySelectorAll(".form-error").forEach((el) => (el.textContent = ""));
    }

    /* ─── Toast ─── */
    function toast(message, type = "info") {
        const el = document.createElement("div");
        el.className = `toast toast--${type}`;
        el.textContent = message;
        toastContainer.appendChild(el);
        setTimeout(() => {
            el.classList.add("removing");
            setTimeout(() => el.remove(), 300);
        }, 3000);
    }

    /* ─── Event: form submit ─── */
    userForm.addEventListener("submit", async (e) => {
        e.preventDefault();
        if (!validate()) return;

        const id = $("#userId").value;
        const payload = {
            FirstName: $("#userFirstName").value.trim(),
            LastName: $("#userLastName").value.trim(),
            Age: parseInt($("#userAge").value.trim(), 10),
            Email: $("#userEmail").value.trim(),
        };

        try {
            if (id) {
                await api(`${API}?action=update&id=${id}`, {
                    method: "POST",
                    body: JSON.stringify(payload),
                });
                toast("Пользователь обновлён", "success");
            } else {
                await api(API, {
                    method: "POST",
                    body: JSON.stringify(payload),
                });
                toast("Пользователь создан", "success");
            }
            closeModal();
            await loadUsers();
        } catch (err) {
            toast(err.message, "error");
        }
    });

    /* ─── Event: table actions (delegation) ─── */
    tbody.addEventListener("click", async (e) => {
        const btn = e.target.closest("[data-action]");
        if (!btn) return;

        const action = btn.dataset.action;
        const id = parseInt(btn.dataset.id, 10);

        if (action === "edit") {
            const user = allUsers.find((u) => u.Id === id);
            if (user) openModal(user);
        }

        if (action === "delete") {
            if (!confirm("Удалить пользователя?")) return;
            try {
                await api(`${API}?action=delete&id=${id}`, { method: "POST" });
                toast("Пользователь удалён", "success");
                await loadUsers();
            } catch (err) {
                toast(err.message, "error");
            }
        }
    });

    /* ─── Event: search ─── */
    searchInput.addEventListener("input", (e) => render(e.target.value));

    /* ─── Event: modal open/close ─── */
    $("#btnOpenModal").addEventListener("click", () => openModal());
    $("#btnCloseModal").addEventListener("click", closeModal);
    $("#btnCancel").addEventListener("click", closeModal);

    modalOverlay.addEventListener("click", (e) => {
        if (e.target === modalOverlay) closeModal();
    });

    document.addEventListener("keydown", (e) => {
        if (e.key === "Escape" && modalOverlay.classList.contains("active")) closeModal();
    });

    /* ─── Init ─── */
    loadUsers();
})();
