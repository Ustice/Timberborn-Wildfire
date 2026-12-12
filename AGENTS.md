# Wildfire

- Follow the [gameplay design](docs/DESIGN.md). Use [GitHub milestones](https://github.com/Ustice/Timberborn-Wildfire/milestones) and issues for ongoing work.
- Keep simulation rules independent of Timberborn. Share the implementation between experiments and the game.
- Use Bun and .NET 10. See [README](README.md) for checks. Distinguish portable tests, Unity shader execution and live gameplay evidence.
- Check the QA lock and running processes before controlling Timberborn. Use one controller and disposable or copied saves. Launch normally without CLI arguments.
