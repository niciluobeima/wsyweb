/**
 * 网络请求封装
 *
 * 统一处理三件事：
 *   1. 拼 baseUrl、带上 Authorization
 *   2. 按后端约定解包 { code, message, data }
 *   3. 401 时清登录态并引导去「我的」页登录
 *
 * 页面里只需要：
 *   const data = await request({ url: '/api/Mini/overview' });
 */

function getBaseUrl() {
  const app = getApp();
  if (app && typeof app.getApiBase === 'function') return app.getApiBase();
  return (app && app.globalData && app.globalData.apiBaseUrl) || 'http://localhost:8899';
}

function getToken() {
  const app = getApp();
  return (app && app.globalData && app.globalData.token) || '';
}

function request(options) {
  return new Promise((resolve, reject) => {
    const token = getToken();

    wx.request({
      url: getBaseUrl() + options.url,
      method: options.method || 'GET',
      data: options.data || {},
      timeout: 15000,
      header: {
        'Content-Type': 'application/json',
        'Authorization': token ? 'Bearer ' + token : ''
      },
      success(res) {
        // 未登录 / token 过期
        if (res.statusCode === 401) {
          handleUnauthorized();
          reject(new Error('登录已过期'));
          return;
        }

        if (res.statusCode !== 200) {
          reject(new Error('服务异常（HTTP ' + res.statusCode + '）'));
          return;
        }

        const body = res.data || {};

        if (body.code === 0) {
          resolve(body.data);
          return;
        }

        if (body.code === 401) {
          handleUnauthorized();
          reject(new Error(body.message || '登录已过期'));
          return;
        }

        reject(new Error(body.message || '请求失败'));
      },
      fail(err) {
        reject(new Error('网络异常，请检查网络或服务地址'));
      }
    });
  });
}

function handleUnauthorized() {
  const app = getApp();
  if (app) app.clearLogin();

  wx.showToast({ title: '请先登录', icon: 'none' });

  // 已经在「我的」页就不重复跳
  const pages = getCurrentPages();
  const current = pages.length ? pages[pages.length - 1].route : '';
  if (current !== 'pages/mine/index') {
    setTimeout(() => {
      wx.switchTab({ url: '/pages/mine/index' });
    }, 600);
  }
}

module.exports = {
  request,
  get: (url, data) => request({ url, data, method: 'GET' }),
  post: (url, data) => request({ url, data, method: 'POST' })
};
