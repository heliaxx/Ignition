using Godot;
using System;

public partial class State : Node
{

	public StateMachine stateMachine;
	protected Node3D Entity;

	public virtual void Enter() {}
	public virtual void Exit() {}

	public void Init(StateMachine machine)
	{
		stateMachine = machine;
		Entity = machine.GetParent<Node3D>();
	}
	public virtual void PhysicsUpdate(float delta) {}

}
