const { get, post } = require('../../utils/request');

Page({
  data: {
    loggedIn: false,
    userInfo: null,
    userName: '',
    password: '',
    submitting: false,
    config: {
      wechatConfigured: false,
      subscribeTemplateId: ''
    },
    serverInfo: '',
    apiBase: ''
  },

  onShow() {
    const app = getApp();

    this.setData({
      loggedIn: app.isLoggedIn(),
      userInfo: app.globalData.userInfo,
      apiBase: app.getApiBase()
    });

    if (app.isLoggedIn()) app.updateAlarmBadge();

    this.loadConfig();
  },

  /* ---------------- 服务地址配置 ---------------- */

  onApiBaseInput(e) {
    this.setData({ apiBase: e.detail.value });
  },

  /** 保存服务地址：现场换网段/换服务器时用，不用重新上传代码 */
  onSaveApiBase() {
    const raw = (this.data.apiBase || '').trim();

    if (!raw) {
      wx.showToast({ title: '请填写服务地址', icon: 'none' });
      return;
    }

    if (!/^https?:\/\//i.test(raw)) {
      wx.showToast({ title: '地址要以 http:// 或 https:// 开头', icon: 'none' });
      return;
    }

    const saved = getApp().setApiBase(raw);
    this.setData({ apiBase: saved });

    // 立刻用新地址探一次，让上面的「服务端状态」当场给出结果
    this.loadConfig();

    wx.showModal({
      title: '已保存',
      content: '服务地址已改为：\n' + saved + '\n\n如果换了服务器，请退出登录后用同一账号重新登录。',
      showCancel: false
    });
  },

  onResetApiBase() {
    const app = getApp();
    const def = app.resetApiBase();
    this.setData({ apiBase: def });
    wx.showToast({ title: '已恢复默认', icon: 'none' });
  },

  /** 读服务端配置：是否配了微信参数、订阅模板 Id */
  loadConfig() {
    get('/api/Mini/config')
      .then(config => {
        this.setData({
          config: config || { wechatConfigured: false, subscribeTemplateId: '' },
          serverInfo: config && config.wechatConfigured
            ? '微信参数已配置'
            : '微信参数未配置（后台「参数配置」里填 AppId / AppSecret / 模板 Id）'
        });
      })
      .catch(() => {
        this.setData({ serverInfo: '无法连接服务端，请检查网络' });
      });
  },

  onUserNameInput(e) {
    this.setData({ userName: e.detail.value });
  },

  onPasswordInput(e) {
    this.setData({ password: e.detail.value });
  },

  /** 登录：先 wx.login 拿 code（没配 AppId 时 code 为空，后端允许） */
  onLogin() {
    const userName = (this.data.userName || '').trim();
    const password = this.data.password || '';

    if (!userName) { wx.showToast({ title: '请输入账号', icon: 'none' }); return; }
    if (!password) { wx.showToast({ title: '请输入密码', icon: 'none' }); return; }

    this.setData({ submitting: true });

    wx.login({
      success: (res) => this.doLogin(res.code),
      fail: () => this.doLogin('')
    });
  },

  doLogin(code) {
    post('/api/Mini/login', {
      code: code || '',
      userName: (this.data.userName || '').trim(),
      password: this.data.password || ''
    })
      .then(data => {
        const app = getApp();
        const profile = {
          userId: data.userId,
          realName: data.realName,
          alertLevelId: data.alertLevelId || null,
          alertLevelName: data.alertLevelName || '',
          alertLevelSort: data.alertLevelSort || null
        };
        app.saveLogin(data.token, profile);

        this.setData({
          loggedIn: true,
          userInfo: profile,
          password: '',
          submitting: false
        });

        wx.showToast({ title: '登录成功', icon: 'success' });

        setTimeout(() => {
          wx.switchTab({ url: '/pages/index/index' });
        }, 800);
      })
      .catch(err => {
        this.setData({ submitting: false });

        // 4010 表示需要绑定
        wx.showModal({
          title: '登录失败',
          content: err.message || '请检查账号密码',
          showCancel: false
        });
      });
  },

  /** 开启报警通知：订阅消息授权 + 上报次数 */
  onSubscribe() {
    const templateId = this.data.config.subscribeTemplateId;

    if (!templateId) {
      wx.showModal({
        title: '暂不可用',
        content: '服务端还没有配置订阅消息模板 Id。\n\n请让管理员在后台「参数配置」里填写 Mini.SubscribeTemplateId，并在微信公众平台选择对应的模板。\n\n在配置之前，报警仍可在「报警」页查看。',
        showCancel: false
      });
      return;
    }

    wx.requestSubscribeMessage({
      tmplIds: [templateId],
      success: (res) => {
        if (res[templateId] === 'accept') {
          post('/api/Mini/subscribe', { count: 1 })
            .then(() => {
              wx.showToast({ title: '已开启报警通知', icon: 'success' });
            })
            .catch(err => {
              wx.showToast({ title: err.message || '开启失败', icon: 'none' });
            });
        } else {
          wx.showToast({ title: '未授权，将收不到推送', icon: 'none' });
        }
      },
      fail: () => {
        wx.showToast({ title: '授权失败', icon: 'none' });
      }
    });
  },

  onLogout() {
    wx.showModal({
      title: '确认退出',
      content: '退出后需要重新输入账号密码登录。',
      success: (res) => {
        if (!res.confirm) return;

        const app = getApp();
        app.clearLogin();

        this.setData({ loggedIn: false, userInfo: null, userName: '', password: '' });
        wx.showToast({ title: '已退出', icon: 'none' });
      }
    });
  }
});
