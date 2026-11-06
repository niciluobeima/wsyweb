/* =========================================================
   环境监测系统 · 前端通用脚本
   只依赖原生 fetch，不引 jQuery。所有接口都返回 {code,message,data}。
   ========================================================= */

(function (window, document) {
    'use strict';

    var wsy = {};

    /* ---------------- 提示 ---------------- */

    var toastTimer = null;

    wsy.toast = function (message, type) {
        var el = document.getElementById('wsyToast');
        if (!el) {
            el = document.createElement('div');
            el.id = 'wsyToast';
            el.className = 'wsy-toast';
            document.body.appendChild(el);
        }

        el.textContent = message || '';
        el.className = 'wsy-toast show' + (type ? ' ' + type : '');

        clearTimeout(toastTimer);
        toastTimer = setTimeout(function () {
            el.className = 'wsy-toast';
        }, 2600);
    };

    wsy.ok = function (message) {
        wsy.toast(message || '操作成功', 'success');
    };

    wsy.error = function (message) {
        wsy.toast(message || '操作失败', 'error');
    };

    /* ---------------- 请求 ---------------- */

    function buildQuery(params) {
        if (!params) return '';
        var parts = [];
        for (var key in params) {
            if (!params.hasOwnProperty(key)) continue;
            var value = params[key];
            if (value === null || value === undefined || value === '') continue;
            parts.push(encodeURIComponent(key) + '=' + encodeURIComponent(value));
        }
        return parts.length ? '?' + parts.join('&') : '';
    }

    /**
     * GET 请求，返回 data 部分。
     */
    wsy.get = function (url, params) {
        return fetch(url + buildQuery(params), {
            method: 'GET',
            credentials: 'same-origin',
            headers: { 'Accept': 'application/json', 'X-Requested-With': 'XMLHttpRequest' }
        }).then(handleResponse);
    };

    /**
     * POST 请求。data 是普通对象，按表单编码提交（配合 MVC 的模型绑定）。
     */
    wsy.post = function (url, data) {
        var body = new URLSearchParams();
        if (data) {
            for (var key in data) {
                if (!data.hasOwnProperty(key)) continue;
                var value = data[key];
                if (value === null || value === undefined) value = '';
                body.append(key, value);
            }
        }

        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: {
                'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8',
                'Accept': 'application/json',
                'X-Requested-With': 'XMLHttpRequest'
            },
            body: body.toString()
        }).then(handleResponse);
    };

    function handleResponse(response) {
        if (response.status === 401) {
            window.location.href = '/Account/Login';
            return Promise.reject(new Error('未登录'));
        }

        if (!response.ok) {
            return Promise.reject(new Error('请求失败：HTTP ' + response.status));
        }

        return response.json().then(function (json) {
            if (json && json.code === 401) {
                window.location.href = '/Account/Login';
                return Promise.reject(new Error('未登录'));
            }
            return json;
        });
    }

    /**
     * 带提示的 POST：成功弹绿字，失败弹红字并返回 null。
     */
    wsy.submit = function (url, data, successMessage) {
        return wsy.post(url, data).then(function (res) {
            if (res.code === 0) {
                wsy.ok(successMessage || res.message);
                return res;
            }
            wsy.error(res.message);
            return null;
        }).catch(function (err) {
            wsy.error(err.message || '网络异常');
            return null;
        });
    };

    /* ---------------- 确认框 ---------------- */

    wsy.confirm = function (message, onConfirm) {
        if (window.confirm(message || '确定执行该操作吗？')) {
            onConfirm();
        }
    };

    /* ---------------- 工具 ---------------- */

    wsy.escape = function (text) {
        if (text === null || text === undefined) return '';
        return String(text)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    };

    /**
     * 从表单元素收集数据成对象。data-name 优先于 name，
     * 这样页面上的 name 可以保持语义，接口字段也能对上。
     */
    wsy.formData = function (container) {
        var result = {};
        if (!container) return result;

        var fields = container.querySelectorAll('input[name], select[name], textarea[name]');
        for (var i = 0; i < fields.length; i++) {
            var el = fields[i];
            if (el.type === 'checkbox') {
                result[el.name] = el.checked;
            } else if (el.type === 'radio') {
                if (el.checked) result[el.name] = el.value;
            } else {
                result[el.name] = el.value;
            }
        }
        return result;
    };

    /** 数字格式化：保留指定位数，空值显示 -- */
    wsy.num = function (value, digits) {
        if (value === null || value === undefined || value === '') return '--';
        var n = Number(value);
        if (isNaN(n)) return '--';
        return n.toFixed(digits === undefined ? 1 : digits);
    };

    /** 时间格式化 */
    wsy.time = function (value) {
        if (!value) return '--';
        return String(value).replace('T', ' ').substring(0, 19);
    };

    /* ---------------- 页面初始化 ---------------- */

    document.addEventListener('DOMContentLoaded', function () {
        // 侧边栏收起状态记忆
        var collapsed = localStorage.getItem('wsy_sidebar_collapsed');
        if (collapsed === '1') document.body.classList.add('sidebar-collapsed');

        var toggle = document.getElementById('sidebarToggle');
        if (toggle) {
            toggle.addEventListener('click', function () {
                if (window.innerWidth <= 992) {
                    document.body.classList.toggle('sidebar-open');
                } else {
                    document.body.classList.toggle('sidebar-collapsed');
                    localStorage.setItem('wsy_sidebar_collapsed',
                        document.body.classList.contains('sidebar-collapsed') ? '1' : '0');
                }
            });
        }

        // 固定布局：给内容区最后一张卡打标记。
        // 不能用 CSS 的 :last-child —— 页面底部常跟着弹窗/脚本，最后一张卡并不是最后一个子元素，
        // 匹配不上会导致列表卡不被拉伸、内容被 body 的 overflow:hidden 裁掉（整页看着像空的）。
        if (document.body.classList.contains('page-fixed-list')) {
            var content = document.querySelector('.wsy-content');
            if (content) {
                var cards = content.querySelectorAll(':scope > .wsy-card');
                if (cards.length) {
                    cards[cards.length - 1].classList.add('is-main-card');
                }
            }
        }
    });

    window.wsy = wsy;

})(window, document);
