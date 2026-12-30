import { useLanguage } from '../i18n/language.ts'
import type { Language } from '../i18n/messages.ts'
import type { Failure } from './api.ts'

const en = {
  signIn: 'Sign in', signOut: 'Sign out', createWorkspace: 'Create a workspace', haveAccount: 'Already have an account?', noAccount: 'New to PropSelect?',
  email: 'Email', password: 'Password', newPassword: 'Password', passwordHint: 'At least 10 characters. A few unrelated words work well.',
  yourName: 'Your name', companyName: 'Company name',
  joinTitle: (name: string) => `Join ${name}`, joinText: (email: string, role: string) => `You’re joining as ${email}. Role: ${role}.`,
  joinExisting: 'You already have an account. Enter its password to join.', join: 'Join workspace',
  inviteGone: 'This invitation no longer works', inviteGoneText: 'It may have expired, been used or been replaced. Ask for a new link.',
  chooseWorkspace: 'Choose a workspace', noWorkspaces: 'You’re not a member of any workspace. Ask an owner or administrator for an invitation link.',
  projects: 'Projects', inquiries: 'Inquiries', unitTypes: 'Unit types', team: 'Team', activity: 'Change history', menu: 'Workspace menu', switchWorkspace: 'Switch workspace',
  save: 'Save', saving: 'Saving…', cancel: 'Cancel', edit: 'Edit', delete: 'Delete', close: 'Close', actions: 'Actions',
  newProject: 'New project', editProject: 'Edit project', noProjects: 'No projects yet. Create one to add buildings and units.', noProjectsView: 'No projects yet.',
  code: 'Code', slug: 'Public address', slugHint: 'Ends the buyer page link. Letters, digits and hyphens.', slugWarn: 'Changing this breaks links you have already shared.',
  nameEn: 'Name in English', nameAr: 'Name in Arabic', locationEn: 'Location in English', locationAr: 'Location in Arabic', currency: 'Currency', showPrices: 'Show prices to buyers',
  draft: 'Draft', published: 'Published', publish: 'Publish', unpublish: 'Unpublish', viewPage: 'Open buyer page',
  publishAsk: 'Publish this project? Anyone with the link will see its buildings, units and prices you chose to show.', unpublishAsk: 'Unpublish this project? The buyer page stops working until you publish again.',
  noPlan: 'Buyers see a list of buildings. The interactive plan comes with masterplan upload.',
  buildings: 'Buildings and villas', newBuilding: 'New building', editBuilding: 'Edit building', noBuildings: 'No buildings yet.', deleteBuilding: (c: string) => `Delete building ${c}?`,
  lowestFloor: 'Lowest floor', highestFloor: 'Highest floor', floorsHint: '0 is the ground floor and −1 the basement. Leave both empty for a villa.', floors: 'Floors', noFloors: 'Villa',
  units: 'Units', available: 'Available', order: 'Order',
  paymentPlans: 'Payment plans', newPlan: 'New payment plan', noPlans: 'No payment plans yet.', downPayment: 'Down payment %', years: 'Years', deletePlan: 'Delete this payment plan?',
  newUnit: 'New unit', editUnit: (n: string) => `Unit ${n}`, noUnits: 'No units yet.', deleteUnit: (n: string) => `Delete unit ${n}?`, number: 'Number', floor: 'Floor', type: 'Type', area: 'Area (m²)',
  bedrooms: 'Bedrooms', bathrooms: 'Bathrooms', price: 'Price', priceHint: 'Leave empty for “Price on request”.', status: 'Status', onRequest: 'On request',
  needType: 'Add a unit type first.', goTypes: 'Go to unit types',
  newType: 'New unit type', editType: 'Edit unit type', noTypes: 'No unit types yet. Add one, such as “Two-bedroom apartment”.', deleteType: (n: string) => `Delete ${n}?`, choose: 'Choose…',
  allStatuses: 'All', noInquiries: 'No inquiries here yet.', received: 'Received', buyer: 'Buyer', request: 'Request', about: 'About', previous: 'Previous', next: 'Next', pageOf: (a: number, b: number) => `Page ${a} of ${b}`,
  prefers: 'Wrote in', arabic: 'Arabic', english: 'English',
  invite: 'Invite someone', role: 'Role', inviteMake: 'Create link', linkTitle: 'Invitation link', linkText: 'Send this to them yourself. It works once, for 7 days, and can’t be shown again.', copy: 'Copy link', copied: 'Copied',
  pending: 'Waiting to join', expires: 'Expires', revoke: 'Cancel invitation', revokeAsk: (e: string) => `Cancel the invitation for ${e}? Their link stops working.`, you: 'you', changeAccess: 'Change access',
  importAccess: 'Import from Excel', importAccessHint: 'Owners and administrators can always import everything, whatever is chosen here.',
  importLevels: { none: 'No import', offers: 'Prices and availability', everything: 'Everything, including new units' },
  restrictedColumns: 'Your access covers prices and availability only. Columns not used:',
  importRulesOffers: [
    'You can change the prices and availability of existing units. Other columns are not used.',
    'Download the current units, edit them in Excel, then choose the saved file here. Your own list also works.',
    'Building and unit are required to find each unit, with a price or status column.',
    'Units that aren’t in the file stay as they are. Rows hidden in Excel are included.',
  ],
  remove: 'Remove', removeAsk: (n: string) => `Remove ${n}? They lose access immediately.`, joined: 'Joined', name: 'Name',
  noActivity: 'No changes yet.', emptyValue: 'empty', newer: 'Newer', older: 'Older', added: 'Added', changedCount: 'Changed',
  importTitle: 'Import from Excel', importIntro: 'Add or update many units at once. You’ll see every change before anything is saved.',
  importRules: [
    'Download the current units, edit them in Excel, then choose the saved file here. Your own list also works.',
    'Building and unit are required to find each unit. For a price update, those two and a price column are enough.',
    'Buildings, floors and unit types must already exist here.',
    'Units that aren’t in the file stay as they are. Rows hidden in Excel are included.',
  ],
  chooseFile: 'Choose Excel file', chooseAnother: 'Choose another file', downloadUnits: 'Download units (Excel)', checking: 'Checking the file…', importing: 'Importing…',
  previewTitle: 'What will change', unchangedText: (n: string) => `Already up to date: ${n}.`, notInFileText: (n: string) => `Not in the file, left as they are: ${n}.`, ignoredColumns: 'Columns not used:',
  fixProblems: 'Fix these rows in Excel, save, then choose the file again. Nothing is imported until every row is right.', nothingToImport: 'Everything in the file already matches. There’s nothing to import.',
  importNow: (n: string) => `Import (${n})`, importDone: 'Import finished', importDoneText: (x: string, y: string) => `Units added: ${x}. Units changed: ${y}.`, backToProject: 'Back to project',
  previewOutdated: 'Someone changed this project after you checked the file. Nothing was imported. Review the updated changes below.',
  rowKinds: { problem: 'Problems', changed: 'Changed', added: 'New' }, unit: 'Unit', excelRow: 'Excel row', whatToFix: 'What to fix', details: 'Details',
  showingRows: (x: string, y: string) => `Showing the first ${x} of ${y}.`,
  importFields: { building: 'Building', number: 'Unit', floor: 'Floor', type: 'Type', area: 'Area', bedrooms: 'Bedrooms', bathrooms: 'Bathrooms', price: 'Price', status: 'Status' },
  fileErrors: {
    notExcel: 'This file can’t be read. Save it in Excel as “Excel Workbook (.xlsx)”, without a password, then try again.', tooLarge: 'This file is too large. Use up to 5 MB, without pictures.',
    tooManyRows: 'This file has more than 5,000 units. Split it into smaller files.', noColumns: 'We couldn’t find the “Building” and “Unit” column headings. Download the current units to see the layout.',
    noOfferColumns: 'This file has no price or status column. Your access covers only those.',
    noRows: 'There are no units under the headings.', duplicateColumn: 'Two columns have the same meaning, such as “Price” and “Total price”. Remove one.',
  } as Record<string, string>,
  rowErrors: {
    required: 'Missing.', unknownBuilding: 'No such building in this project.', unknownType: 'No such unit type. Add it under Unit types first.', unknownFloor: 'This building doesn’t have that floor.',
    newUnit: 'This unit doesn’t exist yet, and your access doesn’t include adding units.',
    noFloors: 'Villas have no floors. Leave this empty.', ambiguous: 'This name matches more than one. Give each a different name first.', duplicate: 'This unit is already in the file on an earlier row.',
    code: 'Use only English letters, digits and single hyphens.', tooLong: 'Too long.', number: 'Not a clear number.', invalid: 'Outside the allowed range.', status: 'Use Available, Reserved, Sold or Not for sale.', formula: 'The formula has no result.',
  } as Record<string, string>,
  forbidden: 'Your role doesn’t include this page.', forbiddenText: 'Ask an owner or administrator if you need it.', back: 'Go to projects',
  roles: { owner: 'Owner', administrator: 'Administrator', projectManager: 'Project manager', salesManager: 'Sales manager', viewer: 'Viewer' },
  roleHints: {
    owner: 'Everything, including other owners', administrator: 'Everything except managing owners', projectManager: 'Projects, units and prices. No inquiries',
    salesManager: 'Prices, availability and inquiries', viewer: 'Can look, can’t change. No inquiries',
  },
  unitStatus: { available: 'Available', reserved: 'Reserved', sold: 'Sold', notForSale: 'Not for sale' },
  inquiryStatus: { new: 'New', contacted: 'Contacted', closed: 'Closed' },
  inquiryType: { information: 'Information', callback: 'Call back', siteVisit: 'Site visit' },
  actionNames: { created: 'added', updated: 'changed', deleted: 'deleted' },
  entities: { Project: 'project', Building: 'building', Unit: 'unit', UnitType: 'unit type', PaymentPlan: 'payment plan', Inquiry: 'an inquiry', Membership: 'member', Invitation: 'invitation', Import: 'units from' } as Record<string, string>,
  fields: {
    ImportAccess: 'Import from Excel',
    Price: 'Price', Status: 'Status', Role: 'Role', Code: 'Code', Slug: 'Public address', Number: 'Number', Area: 'Area', Bedrooms: 'Bedrooms', Bathrooms: 'Bathrooms', ShowPrices: 'Show prices', CurrencyCode: 'Currency',
    SortOrder: 'Order', NameEn: 'English name', NameAr: 'Arabic name', LocationEn: 'English location', LocationAr: 'Arabic location', FloorId: 'Floor', UnitTypeId: 'Type',
  } as Record<string, string>,
  errors: {
    required: 'Fill this in.', invalid: 'Check this value.', tooLong: 'This is too long.', code: 'Use only English letters, digits and single hyphens.', taken: 'This is already in use.',
    short: 'Use at least 10 characters.', wrong: 'The email or password is wrong.', locked: 'Too many attempts. Try again in 15 minutes.', alreadyMember: 'This person is already in the team.',
    changed: 'Someone else changed this while you had it open. Close this and open it again to see the current values.', inUse: 'This is in use, so it can’t be deleted.',
    floorInUse: 'Some of the floors you’re removing still have units.', noUnits: 'Add at least one unit that is for sale before publishing.', lastOwner: 'A workspace needs at least one owner. Make someone else an owner first.',
    forbidden: 'Your role doesn’t allow this.', tooMany: 'Too many attempts. Wait a minute, then try again.', gone: 'This no longer exists. Reload the page.', failed: 'That didn’t work. Check your connection and try again.',
  } as Record<string, string>,
}

export type AdminMessages = typeof en

const ar: AdminMessages = {
  signIn: 'تسجيل الدخول', signOut: 'تسجيل الخروج', createWorkspace: 'إنشاء مساحة عمل', haveAccount: 'لديك حساب بالفعل؟', noAccount: 'جديد على PropSelect؟',
  email: 'البريد الإلكتروني', password: 'كلمة المرور', newPassword: 'كلمة المرور', passwordHint: '10 أحرف على الأقل. يمكنك استخدام عدة كلمات غير مترابطة.',
  yourName: 'اسمك', companyName: 'اسم الشركة',
  joinTitle: (name) => `الانضمام إلى ${name}`, joinText: (email, role) => `ستنضم بالبريد ${email}. الدور: ${role}.`,
  joinExisting: 'لديك حساب بالفعل. اكتب كلمة مروره للانضمام.', join: 'انضمام',
  inviteGone: 'هذه الدعوة لم تعد صالحة', inviteGoneText: 'ربما انتهت مدتها أو استُخدمت أو استُبدلت. اطلب رابطًا جديدًا.',
  chooseWorkspace: 'اختر مساحة العمل', noWorkspaces: 'لست عضوًا في أي مساحة عمل. اطلب رابط دعوة من المالك أو المدير.',
  projects: 'المشروعات', inquiries: 'الطلبات', unitTypes: 'أنواع الوحدات', team: 'الفريق', activity: 'سجل التغييرات', menu: 'قائمة مساحة العمل', switchWorkspace: 'تغيير مساحة العمل',
  save: 'حفظ', saving: 'جارٍ الحفظ…', cancel: 'إلغاء', edit: 'تعديل', delete: 'حذف', close: 'إغلاق', actions: 'إجراءات',
  newProject: 'مشروع جديد', editProject: 'تعديل المشروع', noProjects: 'لا توجد مشروعات بعد. أنشئ مشروعًا لإضافة المباني والوحدات.', noProjectsView: 'لا توجد مشروعات بعد.',
  code: 'الكود', slug: 'العنوان العام', slugHint: 'نهاية رابط صفحة المشترين. حروف إنجليزية وأرقام وشرطات.', slugWarn: 'تغييره يوقف الروابط التي شاركتها من قبل.',
  nameEn: 'الاسم بالإنجليزية', nameAr: 'الاسم بالعربية', locationEn: 'الموقع بالإنجليزية', locationAr: 'الموقع بالعربية', currency: 'العملة', showPrices: 'إظهار الأسعار للمشترين',
  draft: 'مسودة', published: 'منشور', publish: 'نشر', unpublish: 'إيقاف النشر', viewPage: 'فتح صفحة المشترين',
  publishAsk: 'هل تريد نشر المشروع؟ سيرى كل من لديه الرابط المباني والوحدات والأسعار التي اخترت إظهارها.', unpublishAsk: 'هل تريد إيقاف النشر؟ ستتوقف صفحة المشترين حتى تنشر مرة أخرى.',
  noPlan: 'يرى المشترون قائمة بالمباني. سيتاح المخطط التفاعلي مع رفع المخطط العام.',
  buildings: 'المباني والفيلات', newBuilding: 'مبنى جديد', editBuilding: 'تعديل المبنى', noBuildings: 'لا توجد مبانٍ بعد.', deleteBuilding: (c) => `حذف المبنى ${c}؟`,
  lowestFloor: 'أدنى دور', highestFloor: 'أعلى دور', floorsHint: '0 هو الدور الأرضي و1- البدروم. اترك الخانتين فارغتين للفيلا.', floors: 'الأدوار', noFloors: 'فيلا',
  units: 'الوحدات', available: 'المتاح', order: 'الترتيب',
  paymentPlans: 'أنظمة السداد', newPlan: 'نظام سداد جديد', noPlans: 'لا توجد أنظمة سداد بعد.', downPayment: 'المقدم %', years: 'السنوات', deletePlan: 'حذف نظام السداد؟',
  newUnit: 'وحدة جديدة', editUnit: (n) => `وحدة ${n}`, noUnits: 'لا توجد وحدات بعد.', deleteUnit: (n) => `حذف الوحدة ${n}؟`, number: 'الرقم', floor: 'الدور', type: 'النوع', area: 'المساحة (م²)',
  bedrooms: 'غرف النوم', bathrooms: 'الحمامات', price: 'السعر', priceHint: 'اتركه فارغًا ليظهر «السعر عند الطلب».', status: 'الحالة', onRequest: 'عند الطلب',
  needType: 'أضف نوع وحدة أولًا.', goTypes: 'أنواع الوحدات',
  newType: 'نوع جديد', editType: 'تعديل النوع', noTypes: 'لا توجد أنواع بعد. أضف نوعًا مثل «شقة غرفتين نوم».', deleteType: (n) => `حذف ${n}؟`, choose: 'اختر…',
  allStatuses: 'الكل', noInquiries: 'لا توجد طلبات هنا بعد.', received: 'وقت الوصول', buyer: 'المشتري', request: 'الطلب', about: 'بخصوص', previous: 'السابق', next: 'التالي', pageOf: (a, b) => `صفحة ${a} من ${b}`,
  prefers: 'كتب بـ', arabic: 'العربية', english: 'الإنجليزية',
  invite: 'دعوة شخص', role: 'الدور', inviteMake: 'إنشاء رابط', linkTitle: 'رابط الدعوة', linkText: 'أرسله إليه بنفسك. يعمل مرة واحدة خلال 7 أيام، ولا يمكن عرضه مرة أخرى.', copy: 'نسخ الرابط', copied: 'تم النسخ',
  pending: 'في انتظار الانضمام', expires: 'ينتهي', revoke: 'إلغاء الدعوة', revokeAsk: (e) => `إلغاء دعوة ${e}؟ سيتوقف الرابط عن العمل.`, you: 'أنت', changeAccess: 'تغيير الصلاحيات',
  importAccess: 'الاستيراد من Excel', importAccessHint: 'يمكن للمالك والمسؤول استيراد كل شيء دائمًا، أيًا كان الاختيار هنا.',
  importLevels: { none: 'بدون استيراد', offers: 'الأسعار والإتاحة', everything: 'كل شيء، بما فيه الوحدات الجديدة' },
  restrictedColumns: 'صلاحيتك تشمل الأسعار والإتاحة فقط. أعمدة غير مستخدمة:',
  importRulesOffers: [
    'يمكنك تغيير أسعار الوحدات الموجودة وإتاحتها. الأعمدة الأخرى لا تُستخدم.',
    'نزّل الوحدات الحالية وعدّلها في Excel، ثم اختر الملف المحفوظ هنا. يمكنك أيضًا استخدام قائمتك الخاصة.',
    'عمودا المبنى والوحدة مطلوبان لتحديد كل وحدة، مع عمود للسعر أو الحالة.',
    'الوحدات غير الموجودة في الملف تبقى كما هي. الصفوف المخفية في Excel تدخل في الاستيراد.',
  ],
  remove: 'إزالة', removeAsk: (n) => `إزالة ${n}؟ سيفقد الوصول فورًا.`, joined: 'تاريخ الانضمام', name: 'الاسم',
  noActivity: 'لا توجد تغييرات بعد.', emptyValue: 'فارغ', newer: 'الأحدث', older: 'الأقدم', added: 'أضيف', changedCount: 'عُدّل',
  importTitle: 'استيراد من Excel', importIntro: 'أضف أو حدّث وحدات كثيرة مرة واحدة. سترى كل تغيير قبل حفظ أي شيء.',
  importRules: [
    'نزّل الوحدات الحالية وعدّلها في Excel، ثم اختر الملف المحفوظ هنا. يمكنك أيضًا استخدام قائمتك الخاصة.',
    'عمودا المبنى والوحدة مطلوبان لتحديد كل وحدة. لتحديث الأسعار يكفيان مع عمود السعر.',
    'يجب أن تكون المباني والأدوار وأنواع الوحدات موجودة هنا من قبل.',
    'الوحدات غير الموجودة في الملف تبقى كما هي. الصفوف المخفية في Excel تدخل في الاستيراد.',
  ],
  chooseFile: 'اختيار ملف Excel', chooseAnother: 'اختيار ملف آخر', downloadUnits: 'تنزيل الوحدات (Excel)', checking: 'جارٍ فحص الملف…', importing: 'جارٍ الاستيراد…',
  previewTitle: 'ما الذي سيتغير', unchangedText: (n) => `مطابقة بالفعل: ${n}.`, notInFileText: (n) => `غير موجودة في الملف وستبقى كما هي: ${n}.`, ignoredColumns: 'أعمدة غير مستخدمة:',
  fixProblems: 'صحّح هذه الصفوف في Excel واحفظ الملف ثم اختره مرة أخرى. لن يُستورد شيء حتى تكون كل الصفوف صحيحة.', nothingToImport: 'كل ما في الملف مطابق بالفعل. لا يوجد ما يُستورد.',
  importNow: (n) => `استيراد (${n})`, importDone: 'تم الاستيراد', importDoneText: (x, y) => `وحدات أضيفت: ${x}. وحدات عُدّلت: ${y}.`, backToProject: 'العودة إلى المشروع',
  previewOutdated: 'عدّل شخص آخر هذا المشروع بعد فحص الملف. لم يُستورد شيء. راجع التغييرات المحدثة أدناه.',
  rowKinds: { problem: 'مشكلات', changed: 'معدّلة', added: 'جديدة' }, unit: 'الوحدة', excelRow: 'صف Excel', whatToFix: 'المطلوب تصحيحه', details: 'التفاصيل',
  showingRows: (x, y) => `يظهر أول ${x} من ${y}.`,
  importFields: { building: 'المبنى', number: 'الوحدة', floor: 'الدور', type: 'النوع', area: 'المساحة', bedrooms: 'غرف النوم', bathrooms: 'الحمامات', price: 'السعر', status: 'الحالة' },
  fileErrors: {
    notExcel: 'تعذّرت قراءة الملف. احفظه من Excel بصيغة ‎.xlsx دون كلمة مرور ثم حاول مرة أخرى.', tooLarge: 'الملف كبير جدًا. الحد الأقصى 5 ميجابايت، دون صور.',
    tooManyRows: 'في الملف أكثر من 5,000 وحدة. قسّمه إلى ملفات أصغر.', noColumns: 'لم نجد عنواني العمودين «المبنى» و«الوحدة». نزّل الوحدات الحالية لترى الشكل المطلوب.',
    noOfferColumns: 'لا يوجد في الملف عمود للسعر أو الحالة، وصلاحيتك تشملهما فقط.',
    noRows: 'لا توجد وحدات تحت العناوين.', duplicateColumn: 'عمودان لهما المعنى نفسه، مثل «السعر» و«السعر الإجمالي». احذف أحدهما.',
  },
  rowErrors: {
    required: 'قيمة ناقصة.', unknownBuilding: 'لا يوجد مبنى بهذا الاسم في المشروع.', unknownType: 'لا يوجد نوع بهذا الاسم. أضفه أولًا في أنواع الوحدات.', unknownFloor: 'هذا الدور غير موجود في المبنى.',
    newUnit: 'هذه الوحدة غير موجودة بعد، وصلاحيتك لا تشمل إضافة وحدات.',
    noFloors: 'الفيلا ليس لها أدوار. اترك الخانة فارغة.', ambiguous: 'هذا الاسم ينطبق على أكثر من عنصر. ميّز الأسماء أولًا.', duplicate: 'هذه الوحدة مكررة في صف سابق.',
    code: 'استخدم حروفًا إنجليزية وأرقامًا وشرطات مفردة فقط.', tooLong: 'أطول من المسموح.', number: 'رقم غير واضح.', invalid: 'خارج الحدود المسموحة.', status: 'استخدم: متاح أو محجوز أو مباع أو غير معروض للبيع.', formula: 'المعادلة ليس لها نتيجة.',
  },
  forbidden: 'دورك لا يشمل هذه الصفحة.', forbiddenText: 'اطلبها من المالك أو المدير إذا كنت تحتاجها.', back: 'إلى المشروعات',
  roles: { owner: 'مالك', administrator: 'مدير', projectManager: 'مدير مشروعات', salesManager: 'مدير مبيعات', viewer: 'مشاهد' },
  roleHints: {
    owner: 'كل شيء، بما في ذلك المالكون الآخرون', administrator: 'كل شيء عدا إدارة المالكين', projectManager: 'المشروعات والوحدات والأسعار، دون الطلبات',
    salesManager: 'الأسعار والحالة والطلبات', viewer: 'مشاهدة دون تعديل، ودون الطلبات',
  },
  unitStatus: { available: 'متاح', reserved: 'محجوز', sold: 'مباع', notForSale: 'غير معروض للبيع' },
  inquiryStatus: { new: 'جديد', contacted: 'تم التواصل', closed: 'مغلق' },
  inquiryType: { information: 'معلومات', callback: 'مكالمة', siteVisit: 'زيارة الموقع' },
  actionNames: { created: 'إضافة', updated: 'تعديل', deleted: 'حذف' },
  entities: { Project: 'مشروع', Building: 'مبنى', Unit: 'وحدة', UnitType: 'نوع وحدة', PaymentPlan: 'نظام سداد', Inquiry: 'طلب', Membership: 'عضو', Invitation: 'دعوة', Import: 'وحدات من' },
  fields: {
    ImportAccess: 'الاستيراد من Excel',
    Price: 'السعر', Status: 'الحالة', Role: 'الدور', Code: 'الكود', Slug: 'العنوان العام', Number: 'الرقم', Area: 'المساحة', Bedrooms: 'غرف النوم', Bathrooms: 'الحمامات', ShowPrices: 'إظهار الأسعار', CurrencyCode: 'العملة',
    SortOrder: 'الترتيب', NameEn: 'الاسم بالإنجليزية', NameAr: 'الاسم بالعربية', LocationEn: 'الموقع بالإنجليزية', LocationAr: 'الموقع بالعربية', FloorId: 'الدور', UnitTypeId: 'النوع',
  },
  errors: {
    required: 'املأ هذا الحقل.', invalid: 'راجع هذه القيمة.', tooLong: 'النص أطول من المسموح.', code: 'استخدم حروفًا إنجليزية وأرقامًا وشرطات مفردة فقط.', taken: 'مستخدم بالفعل.',
    short: 'استخدم 10 أحرف على الأقل.', wrong: 'البريد أو كلمة المرور غير صحيحة.', locked: 'محاولات كثيرة. حاول بعد 15 دقيقة.', alreadyMember: 'هذا الشخص عضو في الفريق بالفعل.',
    changed: 'عدّل شخص آخر هذه البيانات وهي مفتوحة لديك. أغلق النافذة وافتحها مرة أخرى لرؤية القيم الحالية.', inUse: 'هذا العنصر مستخدم، لذلك لا يمكن حذفه.',
    floorInUse: 'بعض الأدوار التي تزيلها ما زالت بها وحدات.', noUnits: 'أضف وحدة واحدة معروضة للبيع على الأقل قبل النشر.', lastOwner: 'تحتاج مساحة العمل إلى مالك واحد على الأقل. عيّن مالكًا آخر أولًا.',
    forbidden: 'دورك لا يسمح بهذا.', tooMany: 'محاولات كثيرة. انتظر دقيقة ثم حاول مرة أخرى.', gone: 'لم يعد هذا موجودًا. أعد تحميل الصفحة.', failed: 'لم تنجح العملية. تحقق من اتصالك وحاول مرة أخرى.',
  },
}

const all: Record<Language, AdminMessages> = { en, ar }

export function useAdmin() {
  const language = useLanguage()
  return { ...language, a: all[language.lang] }
}

export function failureText(f: Failure, a: AdminMessages): string {
  if (f.code) return a.errors[f.code] ?? a.errors.failed
  if (f.status === 403) return a.errors.forbidden
  if (f.status === 404) return a.errors.gone
  if (f.status === 429) return a.errors.tooMany
  return a.errors.failed
}
