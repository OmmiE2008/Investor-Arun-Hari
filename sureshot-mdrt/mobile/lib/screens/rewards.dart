import 'package:flutter/material.dart';

import '../app_state.dart';
import '../feedback.dart';
import '../graphics.dart';
import '../links.dart';
import 'programme.dart' show shortDate;

const _ruleIcons = {'report_on_time': Icons.check_circle_outline, 'targets_hit': Icons.track_changes, 'streak_week': Icons.local_fire_department_outlined, 'lesson_done': Icons.menu_book_outlined, 'session_attended': Icons.videocam_outlined, 'policy_verified': Icons.verified_outlined, 'badge_earned': Icons.emoji_events_outlined};
const _ruleLinks = {'report_on_time': '/home', 'targets_hit': '/home', 'streak_week': '/more/discipline', 'lesson_done': '/learn', 'session_attended': '/more/webinars', 'policy_verified': '/plan?tab=business', 'badge_earned': '/more/achievements'};
const _shopIcons = {'trophy': Icons.emoji_events_outlined, 'sparkle': Icons.auto_awesome_outlined, 'megaphone': Icons.campaign_outlined, 'chat': Icons.forum_outlined, 'book': Icons.menu_book_outlined, 'users': Icons.groups_outlined, 'video': Icons.videocam_outlined, 'rupee': Icons.currency_rupee};
Color levelColor(String code) => switch (code) { 'bronze' => const Color(0xFFE2A875), 'silver' => const Color(0xFFD5DBE2), 'gold' => const Color(0xFFFFCF57), 'platinum' => const Color(0xFFC9F0EC), 'diamond' => const Color(0xFFCFE0FF), _ => const Color(0xFFE4E4E0) };
const _green = Color(0xFF1D7A3A);

/// Points, level, this week's league and the rewards they buy. One part shows at a time.
class RewardsScreen extends StatefulWidget {
  const RewardsScreen({super.key});
  @override
  State<RewardsScreen> createState() => _RewardsScreenState();
}

class _RewardsScreenState extends State<RewardsScreen> {
  int tab = 0;
  bool busy = false;

  Future<void> redeem(AppState s, Map item, num balance, Future<void> Function() reload) async {
    final yes = await showModalBottomSheet<bool>(context: context, showDragHandle: true, builder: (ctx) => SafeArea(child: Padding(
      padding: const EdgeInsets.fromLTRB(20, 0, 20, 20),
      child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(item['name'] as String, style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800)),
        const SizedBox(height: 8),
        Text(s.t('pts.confirm', {'n': item['cost'], 'left': balance - (item['cost'] as num)})),
        const SizedBox(height: 4),
        Text(s.t('pts.confirm_help'), style: TextStyle(color: Colors.grey.shade700, fontSize: 13)),
        const SizedBox(height: 14),
        FilledButton(style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(50)), onPressed: () => Navigator.pop(ctx, true), child: Text(s.t('pts.get', {'n': item['cost']}))),
      ]),
    )));
    if (yes != true || busy) return;
    busy = true;
    try {
      await s.api.post('/v1/points/redeem', {'itemId': item['id']});
      if (mounted) toast(context, s.t('pts.redeemed'), cue: Cue.celebrate);
    } catch (e) {
      if (mounted) toast(context, errorText(e, s), cue: Cue.error);
    } finally {
      busy = false;
    }
    await reload();
    s.loadPoints();
  }

  @override
  Widget build(BuildContext context) {
    final s = AppScope.of(context);
    return Scaffold(
      backgroundColor: bandTint(s.band),
      appBar: AppBar(title: Text(s.t('pts.title')), backgroundColor: bandTint(s.band)),
      body: Loader<Map<String, dynamic>>(
        load: () async => Map<String, dynamic>.from(await s.api.get('/v1/points') as Map),
        builder: (context, d, reload) {
          final lv = d['level'] as Map;
          final balance = d['balance'] as num;
          Widget empty(String key) => Padding(padding: const EdgeInsets.all(24), child: Text(s.t(key), textAlign: TextAlign.center));
          Widget card(List<Widget> rows) => Card(margin: EdgeInsets.zero, child: Column(children: [for (final (i, r) in rows.indexed) ...[if (i > 0) const Divider(height: 1), r]]));
          Widget icon(IconData i, Color c) => Container(width: 42, height: 42, decoration: BoxDecoration(color: c.withValues(alpha: 0.12), borderRadius: BorderRadius.circular(12)), child: Icon(i, color: c));

          final shop = (d['shop'] as List).cast<Map>();
          final rules = (d['rules'] as List).cast<Map>().where((r) => r['isActive'] == true);
          final history = (d['history'] as List).cast<Map>();
          final league = d['league'] as Map?;
          final mine = league?['mine'] as Map?;
          final top = ((league?['top'] as List?) ?? const []).cast<Map>();
          final body = switch (tab) {
            0 => shop.isEmpty ? empty('pts.shop_empty') : card([
                for (final i in shop)
                  ListTile(
                    leading: icon(_shopIcons[i['icon']] ?? Icons.emoji_events_outlined, const Color(0xFF6A3FC9)),
                    title: Text(i['name'] as String, style: const TextStyle(fontWeight: FontWeight.w700)),
                    subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text(i['description'] as String),
                      if ((i['cost'] as num) > balance && i['stock'] != 0) Padding(padding: const EdgeInsets.only(top: 6), child: ClipRRect(borderRadius: BorderRadius.circular(4), child: LinearProgressIndicator(minHeight: 5, color: const Color(0xFF6A3FC9), value: (balance / (i['cost'] as num)).clamp(0, 1).toDouble()))),
                    ]),
                    trailing: i['stock'] == 0 ? Text(s.t('pts.sold_out'))
                        : (i['cost'] as num) > balance ? Text(s.t('pts.more_needed', {'n': (i['cost'] as num) - balance}))
                        : FilledButton(onPressed: () => redeem(s, i, balance, reload), child: Text(s.t('pts.get', {'n': i['cost']}))),
                  ),
              ]),
            1 => top.isEmpty ? empty('pts.league_empty') : Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Text(mine == null ? s.t('pts.league_join') : league!['toNext'] == null ? s.t('pts.league_first') : s.t('pts.league_next', {'n': league['toNext']})),
                const SizedBox(height: 8),
                card([
                  for (final r in [...top, if (mine != null && !top.any((r) => r['me'] == true)) mine])
                    ListTile(
                      dense: true,
                      tileColor: r['me'] == true ? bandColor(s.band).withValues(alpha: 0.1) : null,
                      leading: CircleAvatar(radius: 16, backgroundColor: switch (r['rank']) { 1 => levelColor('gold'), 2 => levelColor('silver'), 3 => levelColor('bronze'), _ => const Color(0xFFF1F1EF) }, foregroundColor: Colors.black, child: Text('${r['rank']}')),
                      title: Text(r['me'] == true ? s.t('pts.you') : r['name'] as String, style: TextStyle(fontSize: 15, fontWeight: r['me'] == true ? FontWeight.w800 : FontWeight.w500)),
                      trailing: Text('${r['points']}', style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w800)),
                    ),
                ]),
                const SizedBox(height: 8),
                Text(s.t('pts.league_rule'), style: TextStyle(fontSize: 13, color: Colors.grey.shade700)),
              ]),
            2 => card([
                for (final r in rules)
                  ListTile(leading: icon(_ruleIcons[r['code']] ?? Icons.check_circle_outline, _green), title: Text(s.t('pts.rule.${r['code']}')),
                      trailing: Text('+${r['points']}', style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w800, color: _green)), onTap: () => openLink(context, _ruleLinks[r['code']] ?? '/home')),
              ]),
            _ => history.isEmpty ? empty('pts.history_empty') : card([
                for (final h in history)
                  ListTile(dense: true,
                    title: Text(h['kind'] == 'Earned' && h['ruleCode'] != null ? s.t('pts.rule.${h['ruleCode']}') : h['reason'] as String, style: const TextStyle(fontSize: 15)),
                    subtitle: Text([shortDate(h['at'] as String), if (h['kind'] != 'Earned') s.t('pts.kind.${h['kind']}')].join(', ')),
                    trailing: Text('${(h['points'] as num) > 0 ? '+' : ''}${h['points']}', style: TextStyle(fontSize: 15, fontWeight: FontWeight.w800, color: (h['points'] as num) > 0 ? _green : const Color(0xFFB3261E)))),
              ]),
          };
          return ListView(padding: const EdgeInsets.all(12), children: [
            Container(
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(color: bandDeep(s.band), borderRadius: BorderRadius.circular(18)),
              child: DefaultTextStyle.merge(style: const TextStyle(color: Colors.white, fontSize: 13.5), child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                Row(children: [
                  CircleAvatar(radius: 25, backgroundColor: levelColor(lv['code'] as String), child: const Icon(Icons.emoji_events_outlined, color: Color(0xFF2B2B2B))),
                  const SizedBox(width: 12),
                  Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('$balance', style: const TextStyle(fontSize: 28, height: 1.1, fontWeight: FontWeight.w800)), Text(s.t('pts.to_spend'))])),
                  Column(crossAxisAlignment: CrossAxisAlignment.end, children: [Text(s.t('level.${lv['code']}'), style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800)), Text(s.t('pts.week', {'n': d['thisWeek']}))]),
                ]),
                const SizedBox(height: 10),
                ClipRRect(borderRadius: BorderRadius.circular(5), child: LinearProgressIndicator(minHeight: 8, value: (lv['percent'] as num) / 100, color: const Color(0xFFFFC35C), backgroundColor: Colors.white24)),
                const SizedBox(height: 8),
                Text(lv['nextCode'] == null ? s.t('pts.top_level') : s.t('pts.next_level', {'n': (lv['nextFrom'] as num) - (d['earned'] as num), 'level': s.t('level.${lv['nextCode']}')})),
              ])),
            ),
            const SizedBox(height: 10),
            Row(children: [
              for (final (i, (ic, k)) in const [(Icons.redeem_outlined, 'pts.shop'), (Icons.leaderboard_outlined, 'pts.league'), (Icons.add_circle_outline, 'pts.earn'), (Icons.list_alt, 'pts.history')].indexed) ...[
                if (i > 0) const SizedBox(width: 6),
                Expanded(child: Semantics(selected: tab == i, button: true, child: Material(
                  color: Colors.white,
                  shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12), side: BorderSide(color: tab == i ? bandColor(s.band) : const Color(0xFFDCDCD8))),
                  child: InkWell(borderRadius: BorderRadius.circular(12), onTap: () => setState(() => tab = i), child: Padding(padding: const EdgeInsets.symmetric(vertical: 8), child: Column(children: [
                    Icon(ic, size: 20, color: tab == i ? bandColor(s.band) : Colors.grey.shade700),
                    Text(s.t(k), maxLines: 1, overflow: TextOverflow.ellipsis, style: TextStyle(fontSize: 12, fontWeight: FontWeight.w600, color: tab == i ? bandColor(s.band) : null)),
                  ]))),
                ))),
              ],
            ]),
            const SizedBox(height: 10),
            body,
          ]);
        },
      ),
    );
  }
}
