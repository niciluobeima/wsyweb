const { get, post } = require('../../utils/request');

Page({
  data: {
    loggedIn: false,
    userInfo: null,
    userName: '',
    password: '',
    submitting: false,
    loginTip: '',
    showPwdLogin: false,
    // 绑定码登录（手机号授权走不通时的兜底）
    showCodeLogin: false,
    // 「其他登录方式」整块折叠（默认收起，主界面只留一键登录）
    showMore: false,
    // 「服务器设置」折叠（调试用，不该出现在用户主界面）
    showServer: false,
    bindCode: '',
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

  onTogglePwdLogin() {
    this.setData({ showPwdLogin: !this.data.showPwdLogin, loginTip: '' });
  },

  onToggleCodeLogin() {
    this.setData({ showCodeLogin: !this.data.showCodeLogin, loginTip: '' });
  },

  /** 展开/收起「其他登录方式」 */
  onToggleMore() {
    this.setData({ showMore: !this.data.showMore });
  },

  /** 展开/收起「服务器设置」 */
  onToggleServer() {
    this.setData({ showServer: !this.data.showServer });
  },

  onBindCodeInput(e) {
    this.setData({ bindCode: e.detail.value });
  },

  /**
   * 自助注册 / 一键登录：微信里第一次打开就建号，之后打开直接进。
   * 建出来的号是最小权限（不能登后台、没有报警层级），
   * 层级和角色由管理员在后台补。
   */
  onSelfRegister() {
    if (this.data.submitting) return;

    this.setData({ submitting: true, loginTip: '' });

    wx.login({
      success: (res) => {
        if (!res.code) {
          this.setData({ submitting: false, loginTip: '微信登录失败，请重试' });
          return;
        }
        post('/api/Mini/register', { code: res.code })
          .then(data => this.afterLogin(data))
          .catch(err => {
            this.setData({ submitting: false, loginTip: err.message || '登录失败' });
          });
      },
      fail: () => {
        this.setData({ submitting: false, loginTip: '微信登录失败，请重试' });
      }
    });
  },

  /** 绑定码登录：管理员后台生成 6 位码，工人输入即可绑定微信 */
  onLoginByCode() {
    const code = (this.data.bindCode || '').trim();

    if (code.length < 4) {
      this.setData({ loginTip: '请输入管理员给你的绑定码' });
      return;
    }

    this.setData({ submitting: true, loginTip: '' });

    wx.login({
      success: (res) => {
        post('/api/Mini/loginByCode', { loginCode: res.code, bindCode: code })
          .then(data => this.afterLogin(data))
          .catch(err => {
            this.setData({ submitting: false, loginTip: err.message || '绑定码登录失败' });
          });
      },
      fail: () => {
        this.setData({ submitting: false, loginTip: '微信登录失败，请重试' });
      }
    });
  },

  /**
   * 手机号快捷验证登录（一线人员主入口）。
   * e.detail.code 是 getPhoneNumber 回调的一次性 code，服务端拿它换手机号。
   */
  onGetPhoneNumber(e) {
    if (!e.detail || !e.detail.code) {
      this.setData({ loginTip: '需要允许获取手机号才能进入系统' });
      return;
    }

    const phoneCode = e.detail.code;
    this.setData({ submitting: true, loginTip: '' });

    wx.login({
      success: (res) => {
        post('/api/Mini/loginByPhone', { loginCode: res.code, phoneCode })
          .then(data => this.afterLogin(data))
          .catch(err => {
            this.setData({ submitting: false, loginTip: err.message || '登录失败' });
          });
      },
      fail: () => {
        this.setData({ submitting: false, loginTip: '微信登录失败，请重试' });
      }
    });
  },

  /** 登录成功后的公共处理：存 token 和层级信息，跳到首页 */
  /** 去完善资料页（补姓名和手机号） */
  onGoProfile() {
    wx.navigateTo({ url: '/pages/profile/index' });
  },

  afterLogin(data) {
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
      submitting: false,
      loginTip: ''
    });

    wx.showToast({ title: '登录成功', icon: 'success' });

    setTimeout(() => {
      wx.switchTab({ url: '/pages/index/index' });
    }, 800);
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
      .then(data => this.afterLogin(data))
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
