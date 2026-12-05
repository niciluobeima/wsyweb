/**
 * 环境监测小程序 · 全局逻辑
 *
 * 登录态：
 *   后端返回 JWT，存在 Storage 里，每次请求带在 Authorization 头。
 *   首次使用需要用工号/后台账号绑定一次，之后自动登录。
 *
 * 服务地址：
 *   默认值在下面，也可以在「我的」页里改，改完存 Storage 优先使用 ——
 *   现场换网段或换服务器时不用重新上传代码。
 *
 * 厂内体验版用法（零成本）：
 *   1. 把下面 DEFAULT_API_BASE 改成服务器内网 IP，如 http://192.168.1.10:8899
 *   2. 手机连同一个 WiFi，微信打开体验版
 *   3. 右上角「···」→ 开发调试，打开后不再校验域名和 HTTPS
 */

// ============ 部署时改这里 ============
// 公网正式版：填 https 域名，不带 /api（各页面请求自带 /api 前缀）
//              例 'https://env.yourcompany.com'
//              域名必须在公众平台「开发管理 → 服务器域名」里登记过，且已备案
//              详细步骤见 docs/公网部署清单.md
// 厂内体验版：填 http://服务器内网IP:8899，手机上点「···」→ 开发调试 跳过域名校验
const DEFAULT_API_BASE = 'http://192.168.1.243:8899';
// =====================================

// Storage 键
const API_BASE_KEY = 'wsy_api_base';
const TOKEN_KEY = 'wsy_token';
const USER_KEY = 'wsy_user';

// tabBar 里「报警」的位置，角标要挂在这一项上
const ALARM_TAB_INDEX = 2;

App({
  globalData: {
    apiBaseUrl: DEFAULT_API_BASE,
    token: '',
    userInfo: null,
    overview: null
  },

  onLaunch() {
    const token = wx.getStorageSync(TOKEN_KEY);
    const userInfo = wx.getStorageSync(USER_KEY);
    const savedBase = wx.getStorageSync(API_BASE_KEY);

    if (savedBase) this.globalData.apiBaseUrl = savedBase;

    if (token) {
      this.globalData.token = token;
      this.globalData.userInfo = userInfo || null;
    }
  },

  /* ---------------- 服务地址 ---------------- */

  getApiBase() {
    return this.globalData.apiBaseUrl || DEFAULT_API_BASE;
  },

  /** 改服务地址，返回规范化后的值 */
  setApiBase(url) {
    const clean = String(url || '').trim().replace(/\/+$/, '');
    if (!clean) return this.getApiBase();

    this.globalData.apiBaseUrl = clean;
    wx.setStorageSync(API_BASE_KEY, clean);
    return clean;
  },

  /** 恢复成代码里的默认地址 */
  resetApiBase() {
    this.globalData.apiBaseUrl = DEFAULT_API_BASE;
    wx.removeStorageSync(API_BASE_KEY);
    return DEFAULT_API_BASE;
  },

  getDefaultApiBase() {
    return DEFAULT_API_BASE;
  },

  /* ---------------- 登录态 ---------------- */

  isLoggedIn() {
    return !!this.globalData.token;
  },

  saveLogin(token, userInfo) {
    this.globalData.token = token;
    this.globalData.userInfo = userInfo;

    wx.setStorageSync(TOKEN_KEY, token);
    wx.setStorageSync(USER_KEY, userInfo);

    // 登录后立刻把角标刷出来，用户不用等下一次切页
    this.updateAlarmBadge();
  },

  clearLogin() {
    this.globalData.token = '';
    this.globalData.userInfo = null;
    this.globalData.overview = null;

    wx.removeStorageSync(TOKEN_KEY);
    wx.removeStorageSync(USER_KEY);

    this.clearAlarmBadge();
  },

  /* ---------------- 报警角标 ---------------- */

  /**
   * 按未处理报警数设置 tabBar 角标。
   * 由调用方已经拿到数字时用（首页概览已经查过一次，不必重复请求）。
   */
  applyAlarmBadge(count) {
    const n = parseInt(count, 10) || 0;

    if (n > 0) {
      wx.setTabBarBadge({
        index: ALARM_TAB_INDEX,
        text: n > 99 ? '99+' : String(n),
        fail() { /* 非 tabBar 页面调用会失败，忽略 */ }
      });
    } else {
      this.clearAlarmBadge();
    }
  },

  /** 主动拉一次未处理数并刷新角标（其它 tab 页 onShow 调用） */
  updateAlarmBadge() {
    if (!this.isLoggedIn()) {
      this.clearAlarmBadge();
      return Promise.resolve(0);
    }

    // 函数内 require，避免 app.js 与 request.js 相互依赖时初始化顺序出问题
    const request = require('./utils/request');

    return request.get('/api/Mini/overview')
      .then(data => {
        this.globalData.overview = data || null;
        const n = (data && data.alarmUnhandled) || 0;
        this.applyAlarmBadge(n);
        return n;
      })
      .catch(() => 0);
  },

  clearAlarmBadge() {
    wx.removeTabBarBadge({
      index: ALARM_TAB_INDEX,
      fail() { /* 忽略 */ }
    });
  }
});
